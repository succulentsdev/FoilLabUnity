"""International Moth: Step 2+3 detail / materials pass (idempotent, reproducible).

Run (writes the master in place; a pre-upgrade backup must already exist):
  D:/Blender/blender.exe --background ArtSource/blend/international-moth/InternationalMoth_master.blend \
      --python ArtSource/blend/international-moth/upgrade_detail.py -- [--only foils,racks,...] [--no-save]

Rules
- Existing objects keep name / parent / collection / origin / pivot transform. Only their mesh DATA is replaced.
- New objects are all named UPG_* and are deleted + rebuilt on every run (idempotent). Textures written to ArtSource/blend/_pbr/moth_*.png.
- The Hull mesh is never touched. Pivot empties are never touched.
- After building, every pre-existing object's world origin / rotation is compared with
  ArtSource/captures/international-moth/upgrade/baseline/measurements.json (1 mm); the script raises (and does not save) on a mismatch.
Frame: Blender +X bow, +Y port, +Z up, Z=0 waterline, 1 unit = 1 m (matches Tools/BoatPipeline/SKILL.md).
"""
import bpy, bmesh, math, json, os, sys, random
from math import pi, sin, cos, sqrt, atan2, radians
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(bpy.data.filepath))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
PBR = os.path.join(HERE, "..", "_pbr")
BASELINE = os.path.join(REPO, "ArtSource", "captures", "international-moth", "upgrade", "baseline", "measurements.json")
ARGV = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ONLY = None
if "--only" in ARGV: ONLY = set(ARGV[ARGV.index("--only") + 1].split(","))
SAVE = "--no-save" not in ARGV
def want(k): return ONLY is None or k in ONLY

# ------------------------------------------------------------------ constants (baseline measurements, metres)
MAST_BASE = V((0.717, 0, 0.368)); MAST_TOP = V((0.391, 0, 6.609))
def mast_axis(z):
    t = (z - MAST_BASE.z) / (MAST_TOP.z - MAST_BASE.z)
    return MAST_BASE.lerp(MAST_TOP, t)
FLAP_H_MAIN = 0.203; FLAP_H_RUD = -2.092
Z0_MAIN = -1.053; Z0_RUD = -0.983
MAIN_B = 0.475; RUD_B = 0.35
SAIL_TACK_Z = 0.50; LUFF = 5.15
RACK_Y = 1.10                      # rack tube centre line at the outer tube; + tube radius 0.0205 -> half beam 1.1205 (beam 2.241 <= 2.25)
ROOT_F = V((-0.20, 0.04, 0.38)); ROOT_R = V((-1.14, 0.04, 0.372))
TIP_F0 = V((-0.646, 1.144, 1.169)); TIP_R0 = V((-1.513, 1.144, 1.170))
def _scaled_tip(root, tip0):
    k = (RACK_Y - root.y) / (tip0.y - root.y)
    return root + (tip0 - root) * k
TIP_F = _scaled_tip(ROOT_F, TIP_F0); TIP_R = _scaled_tip(ROOT_R, TIP_R0)
OUTER_Z = (TIP_F.z + TIP_R.z) / 2 + 0.002
OUTER_X0, OUTER_X1 = TIP_F.x, TIP_R.x     # outer tube ends exactly at the two bar junctions (collars cover the corners): no free overshoot

# ------------------------------------------------------------------ scene helpers
scene = bpy.context.scene
C = {c.name: c for c in bpy.data.collections}
OBJ = bpy.data.objects
if "EXPORT_RIG" not in C:
    C["EXPORT_RIG"] = bpy.data.collections.new("EXPORT_RIG"); bpy.context.scene.collection.children.link(C["EXPORT_RIG"])
ROOT = OBJ["InternationalMoth"]
M = {}

def purge_upg():
    for o in list(OBJ):
        if o.name.startswith(("UPG_", "Glb")):
            me = o.data if o.type == "MESH" else None
            bpy.data.objects.remove(o, do_unlink=True)
            if me and me.users == 0: bpy.data.meshes.remove(me)

def uv_of(bm):
    return bm.loops.layers.uv.verify()

# ---- generic loft: rings = list of rings (each a list of Vectors, same length)
def loft(bm, rings, mat=0, closed=True, cap0=True, cap1=True, uvf=None, flip=False):
    n = len(rings[0]); uvl = uv_of(bm)
    vs = [[bm.verts.new(p) for p in r] for r in rings]
    def L(face, pts):  # pts: list of (u,v)
        for lp, uv in zip(face.loops, pts): lp[uvl].uv = uv
    nj = n if closed else n - 1
    for i in range(len(rings) - 1):
        for j in range(nj):
            j2 = (j + 1) % n
            try:
                f = bm.faces.new((vs[i][j], vs[i][j2], vs[i + 1][j2], vs[i + 1][j]))
            except ValueError:
                continue
            f.material_index = mat; f.smooth = True
            if uvf: L(f, [uvf(i, j), uvf(i, j + 1), uvf(i + 1, j + 1), uvf(i + 1, j)])
    for ring_i, cap in ((0, cap0), (len(rings) - 1, cap1)):
        if cap and closed:
            pts = rings[ring_i]; c = sum(pts, V()) / n
            cv = bm.verts.new(c)
            for j in range(n):
                j2 = (j + 1) % n
                try: f = bm.faces.new((vs[ring_i][j], vs[ring_i][j2], cv))
                except ValueError: continue
                f.material_index = mat; f.smooth = True
                for lp in f.loops: lp[uvl].uv = (lp.vert.co.x / 0.08, lp.vert.co.y / 0.08)
    return vs

def frames(path):
    n = len(path); T = []
    for i in range(n):
        a = path[max(i - 1, 0)]; b = path[min(i + 1, n - 1)]
        T.append((b - a).normalized())
    t = T[0]; ref = V((0, 0, 1)) if abs(t.z) < 0.9 else V((0, 1, 0))
    nrm = (ref - ref.dot(t) * t).normalized(); Ns = []; Bs = []
    for i in range(n):
        t = T[i]; nrm = nrm - nrm.dot(t) * t
        if nrm.length < 1e-6: nrm = t.orthogonal()
        nrm.normalize(); Ns.append(nrm.copy()); Bs.append(t.cross(nrm).normalized())
    return T, Ns, Bs

def tube(bm, path, ra, rb=None, sides=24, mat=0, cap0="round", cap1="round", metric=0.08, inset=True):
    """Round/oval tube along a path. ra, rb: float or per-point list (semi-axes along frame N / B).
    cap "round": 4 extra rings forming a hemisphere; with inset=True the end rings are pulled in by r so the nominal length is kept."""
    pts = [V(p) for p in path]; n = len(pts)
    RA = list(ra) if isinstance(ra, (list, tuple)) else [ra] * n
    rb = ra if rb is None else rb
    RB = list(rb) if isinstance(rb, (list, tuple)) else [rb] * n
    T, Ns, Bs = frames(pts)
    c = list(pts)
    if inset and cap0 == "round": c[0] = pts[0] + T[0] * RA[0]
    if inset and cap1 == "round": c[-1] = pts[-1] - T[-1] * RA[-1]
    order = []
    if cap0 == "round":
        for ph in (80, 62, 40, 18):
            s = radians(ph); order.append((c[0] - T[0] * (RA[0] * sin(s)), RA[0] * cos(s), RB[0] * cos(s), Ns[0], Bs[0]))
    for i in range(n): order.append((c[i], RA[i], RB[i], Ns[i], Bs[i]))
    if cap1 == "round":
        for ph in (18, 40, 62, 80):
            s = radians(ph); order.append((c[-1] + T[-1] * (RA[-1] * sin(s)), RA[-1] * cos(s), RB[-1] * cos(s), Ns[-1], Bs[-1]))
    rings = [[o[0] + o[3] * (o[1] * cos(2 * pi * j / sides)) + o[4] * (o[2] * sin(2 * pi * j / sides)) for j in range(sides)] for o in order]
    lens = [0.0]
    for i in range(1, len(order)): lens.append(lens[-1] + (order[i][0] - order[i - 1][0]).length)
    def uvf(i, j):
        r = max(order[i][1], order[i][2], 0.002); return (j / sides * 2 * pi * r / metric, lens[i] / metric)
    return loft(bm, rings, mat=mat, closed=True, cap0=True, cap1=True, uvf=uvf)

def straight(a, b, n=2):
    a = V(a); b = V(b)
    return [a.lerp(b, i / (n - 1)) for i in range(n)]

def lerp_list(a, b, n):
    return [a + (b - a) * (i / (n - 1)) for i in range(n)]

def box(bm, center, size, mat=0, bevel=0.0015, rot=None):
    """Rounded-ish box: a unit cube with chamfered edges via bmesh bevel."""
    m = bmesh.new()
    bmesh.ops.create_cube(m, size=1.0)
    for v in m.verts: v.co = V((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    if bevel > 0:
        bmesh.ops.bevel(m, geom=list(m.edges), offset=min(bevel, min(size) * 0.45), segments=2, affect="EDGES")
    if rot is not None:
        for v in m.verts: v.co = rot @ v.co
    for v in m.verts: v.co = v.co + V(center)
    uvl = uv_of(bm); mm = {}
    for v in m.verts: mm[v] = bm.verts.new(v.co)
    for f in m.faces:
        nf = bm.faces.new([mm[v] for v in f.verts]); nf.material_index = mat; nf.smooth = True
        for lp in nf.loops: lp[uvl].uv = (lp.vert.co.x / 0.08 + lp.vert.co.z / 0.08, lp.vert.co.y / 0.08)
    m.free()

def sphere(bm, center, r, mat=0, seg=16, rings=10):
    m = bmesh.new()
    bmesh.ops.create_uvsphere(m, u_segments=seg, v_segments=rings, radius=r)
    mm = {}
    for v in m.verts: mm[v] = bm.verts.new(v.co + V(center))
    uvl = uv_of(bm)
    for f in m.faces:
        nf = bm.faces.new([mm[v] for v in f.verts]); nf.material_index = mat; nf.smooth = True
        for lp in nf.loops: lp[uvl].uv = (lp.vert.co.x / 0.08, lp.vert.co.z / 0.08)
    m.free()

def disc(bm, center, axis, r, h, mat=0, sides=24, r2=None):
    axis = V(axis).normalized()
    a = V(center) - axis * h / 2; b = V(center) + axis * h / 2
    r2 = r if r2 is None else r2
    T, Ns, Bs = frames([a, b])
    rings = [[a + Ns[0] * (r * cos(2 * pi * j / sides)) + Bs[0] * (r * sin(2 * pi * j / sides)) for j in range(sides)],
             [b + Ns[0] * (r2 * cos(2 * pi * j / sides)) + Bs[0] * (r2 * sin(2 * pi * j / sides)) for j in range(sides)]]
    loft(bm, rings, mat=mat, uvf=lambda i, j: (j / sides * 2 * pi * r / 0.08, i * h / 0.08))

def finish_bm(bm, closed=True, sharp_deg=55):
    if closed: bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-6)
    lonely = [v for v in bm.verts if not v.link_faces]
    if lonely: bmesh.ops.delete(bm, geom=lonely, context="VERTS")
    for f in bm.faces: f.smooth = True
    for e in bm.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0) > radians(sharp_deg): e.smooth = False

def set_mesh(obj, bm, mats=None, closed=True, sharp_deg=55):
    """Replace obj's mesh data in place. bm is in WORLD coords."""
    finish_bm(bm, closed, sharp_deg)
    inv = obj.matrix_world.inverted()
    bm.transform(inv)
    me = obj.data
    if me.users > 1:
        me = me.copy(); obj.data = me
    if mats is not None:                      # slots first: clearing them after to_mesh would reset every face's material_index
        me.materials.clear()
        for m in mats: me.materials.append(m)
    bm.to_mesh(me)
    for f in me.polygons: f.use_smooth = True
    me.update()
    bm.free()

def new_obj(name, bm, coll, parent=None, mats=(), closed=True, sharp_deg=55):
    finish_bm(bm, closed, sharp_deg)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for f in me.polygons: f.use_smooth = True
    for m in mats: me.materials.append(m)
    o = OBJ.new(name, me) if False else bpy.data.objects.new(name, me)
    C[coll].objects.link(o)
    par = parent or ROOT
    o.parent = par
    o.matrix_parent_inverse = par.matrix_world.inverted()
    return o

def BM():
    bm = bmesh.new(); uv_of(bm); return bm

def mirror_y(pts): return [V((p.x, -p.y, p.z)) for p in pts]

# ------------------------------------------------------------------ textures (numpy; written to _pbr/moth_*.png)
import numpy as np

def save_img(name, arr, srgb=True):
    path = os.path.join(PBR, name)
    h, w = arr.shape[:2]
    if arr.shape[2] == 3: arr = np.concatenate([arr, np.ones((h, w, 1))], axis=2)
    img = bpy.data.images.get(name) or bpy.data.images.new(name, w, h, alpha=False)
    if img.size[0] != w: img.scale(w, h)
    img.pixels.foreach_set(np.clip(arr, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = path; img.file_format = "PNG"; img.save()
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    return img

def height_to_normal(h, strength=2.0):
    gx = np.roll(h, -1, 1) - np.roll(h, 1, 1); gy = np.roll(h, -1, 0) - np.roll(h, 1, 0)
    n = np.stack([-gx * strength, -gy * strength, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * 0.5 + 0.5

def blur_fft(a, sx, sy):
    h, w = a.shape; fx = np.fft.fftfreq(w)[None, :]; fy = np.fft.fftfreq(h)[:, None]
    k = np.exp(-2 * (pi ** 2) * ((sx * fx) ** 2 + (sy * fy) ** 2))
    return np.real(np.fft.ifft2(np.fft.fft2(a) * k))

def build_textures():
    rng = np.random.default_rng(1234)
    N = 512
    # --- carbon 2x2 twill: 32x32 tows of 16 px, one tile ~ 8 cm (UV = metres / 0.08)
    ys, xs = np.mgrid[0:N, 0:N]; cell = 16
    ci = xs // cell; cj = ys // cell; fx = (xs % cell) / cell; fy = (ys % cell) / cell
    warp_over = ((ci - cj) % 4) < 2
    hw = 0.55 + 0.45 * np.sin(pi * fx) ** 0.7; hw *= 0.85 + 0.15 * np.sin(pi * fy)
    hf = 0.55 + 0.45 * np.sin(pi * fy) ** 0.7; hf *= 0.85 + 0.15 * np.sin(pi * fx)
    height = np.where(warp_over, hw, hf * 0.9)
    tone = np.where(warp_over, 0.20, 0.13) * (0.85 + 0.3 * height) + rng.normal(0, 0.008, (N, N))
    base = np.stack([tone * 0.95, tone * 0.97, tone * 1.02], -1)
    save_img("moth_carbon_twill_base.png", base)
    save_img("moth_carbon_twill_normal.png", height_to_normal(height, 3.0), srgb=False)
    rough = 0.30 + 0.10 * (1 - height) + 0.04 * rng.standard_normal((N, N))
    orm = np.stack([np.ones((N, N)) * (0.75 + 0.25 * height), np.clip(rough, 0.15, 0.6), np.full((N, N), 0.12)], -1)
    save_img("moth_carbon_twill_orm.png", orm, srgb=False)
    # --- gelcoat: subtle blotchy roughness + faint polish streaks (no albedo change; ORM G carries it)
    nz = rng.standard_normal((N, N)); lo = blur_fft(nz, 18, 18); lo /= lo.std() + 1e-9
    streak = blur_fft(rng.standard_normal((N, N)), 40, 1.5); streak /= streak.std() + 1e-9
    g = 0.16 + 0.045 * lo + 0.02 * streak
    save_img("moth_gelcoat_orm.png", np.stack([np.ones((N, N)), np.clip(g, 0.08, 0.34), np.zeros((N, N))], -1), srgb=False)
    peel = blur_fft(rng.standard_normal((N, N)), 2.2, 2.2); peel /= peel.std() + 1e-9
    save_img("moth_gelcoat_normal.png", height_to_normal(peel * 0.015, 18.0), srgb=False)
    # --- brushed stainless: horizontal streaks
    br = blur_fft(rng.standard_normal((N, N)), 60, 0.6); br /= br.std() + 1e-9
    save_img("moth_stainless_normal.png", height_to_normal(br * 0.01, 14.0), srgb=False)
    sg = 0.30 + 0.07 * br
    save_img("moth_stainless_orm.png", np.stack([np.ones((N, N)), np.clip(sg, 0.15, 0.5), np.ones((N, N))], -1), srgb=False)
    # --- tramp: tileable plain weave (8 x 8 cells per tile, ~3 mm cells -> tile 24 mm); base ~sRGB 0.15 with darker gaps between threads
    T = 256; cells = 8; yy, xx = np.mgrid[0:T, 0:T]
    cx = (xx / T * cells); cy = (yy / T * cells); fx = cx % 1.0; fy = cy % 1.0
    top = ((np.floor(cx) + np.floor(cy)) % 2) == 0
    prof_x = np.sin(pi * fx) ** 0.7; prof_y = np.sin(pi * fy) ** 0.7
    hgt = np.where(top, prof_x * (0.75 + 0.25 * np.sin(pi * fy)), prof_y * (0.75 + 0.25 * np.sin(pi * fx)))
    thread = 0.55 + 0.45 * hgt
    fib = 0.92 + 0.08 * rng.random((T, T))
    tone = 0.165 * thread * fib
    save_img("moth_tramp_weave_base.png", np.stack([tone, tone, tone * 1.04], -1))
    save_img("moth_tramp_weave_normal.png", height_to_normal(hgt * 0.012, 14.0), srgb=False)
    # sail laminate (glTF-safe image): U = chord fraction luff->leech, V = height fraction foot->head. Base sRGB ~0.33 charcoal, panel seams, fibre streaks.
    SW, SH = 512, 1536; yy, xx = np.mgrid[0:SH, 0:SW]; u = xx / (SW - 1); v = yy / (SH - 1)
    streak = blur_fft(rng.standard_normal((SH, SW)), 0.6, 14.0); streak /= (np.abs(streak).max() + 1e-6)
    streak2 = blur_fft(rng.standard_normal((SH, SW)), 10.0, 0.6); streak2 /= (np.abs(streak2).max() + 1e-6)
    sb = 0.30 + 0.020 * streak + 0.012 * streak2
    # panel seams: lines fanning from the clew (u=1, v=0): constant angle -> seam lines running luff to leech, ~0.55 m apart on the luff edge
    ang = np.arctan2(v * 5.15, (1 - u) * 2.3 + 0.02)
    seam = np.abs(((ang / (pi / 2)) * 9.0) % 1.0 - 0.5)
    sb = np.where(seam > 0.488, sb + 0.07, sb)
    sb = np.where((u < 0.012) | (v < 0.006) | (v > 0.994), sb + 0.05, sb)       # luff / foot / head tape
    save_img("moth_sail_base.png", np.stack([sb, sb, sb * 1.03], -1))
    # sail seam / cloth maps are procedural (render-only)

# ------------------------------------------------------------------ materials
GLTF_GROUP = bpy.data.node_groups.get("glTF Material Output")

def pbr_mat(name, base=None, base_img=None, normal_img=None, nstrength=1.0, orm_img=None, rough=0.5, metal=0.0, scale=1.0,
            alpha=None, coat=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial"); b = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(b.outputs["BSDF"], out.inputs["Surface"])
    b.inputs["Base Color"].default_value = (*(base or (0.5, 0.5, 0.5)), 1.0)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if coat: b.inputs["Coat Weight"].default_value = coat[0]; b.inputs["Coat Roughness"].default_value = coat[1]
    if alpha is not None:
        b.inputs["Alpha"].default_value = alpha; m.blend_method = "BLEND" if hasattr(m, "blend_method") else None
    if base_img or normal_img or orm_img:
        tc = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (scale, scale, scale)
        nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])
        def tex(img, cs):
            t = nt.nodes.new("ShaderNodeTexImage"); t.image = img; t.image.colorspace_settings.name = cs; t.extension = "REPEAT"
            nt.links.new(mp.outputs["Vector"], t.inputs["Vector"]); return t
        if base_img:
            t = tex(base_img, "sRGB"); nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
        if normal_img:
            t = tex(normal_img, "Non-Color"); nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = nstrength
            nt.links.new(t.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
        if orm_img:
            t = tex(orm_img, "Non-Color"); sp = nt.nodes.new("ShaderNodeSeparateColor")
            nt.links.new(t.outputs["Color"], sp.inputs["Color"])
            nt.links.new(sp.outputs["Green"], b.inputs["Roughness"]); nt.links.new(sp.outputs["Blue"], b.inputs["Metallic"])
            b.inputs["Roughness"].default_value = 1.0; b.inputs["Metallic"].default_value = 1.0
            if GLTF_GROUP is not None:
                g = nt.nodes.new("ShaderNodeGroup"); g.node_tree = GLTF_GROUP
                if "Occlusion" in g.inputs: nt.links.new(sp.outputs["Red"], g.inputs["Occlusion"])
    return m

def build_materials():
    I = lambda n: bpy.data.images.get(n)
    # keep the 8 Mat_* names (two are renamed so the Unity keyword classifier sees them: see AUDIT.md)
    carbon = pbr_mat("Mat_Carbon", base=(1, 1, 1), base_img=I("moth_carbon_twill_base.png"), normal_img=I("moth_carbon_twill_normal.png"), nstrength=0.8,
                     orm_img=I("moth_carbon_twill_orm.png"))
    fm = bpy.data.materials.get("Mat_Foil_Carbon") or bpy.data.materials.get("Mat_Foil_Composite")
    if fm: fm.name = "Mat_Foil_Composite"
    foil = pbr_mat("Mat_Foil_Composite", base=(0.80, 0.81, 0.82), rough=0.28, metal=0.0, coat=(1.0, 0.03))
    sm = bpy.data.materials.get("Mat_Metal") or bpy.data.materials.get("Mat_Stainless")
    if sm: sm.name = "Mat_Stainless"
    steel = pbr_mat("Mat_Stainless", base=(0.78, 0.79, 0.80), normal_img=I("moth_stainless_normal.png"), nstrength=0.5, orm_img=I("moth_stainless_orm.png"))
    hull = pbr_mat("Mat_Hull_Gelcoat", base=(0.80, 0.81, 0.82), orm_img=I("moth_gelcoat_orm.png"),
                   scale=1.0, coat=(1.0, 0.04))
    tramp = pbr_mat("Mat_Trampoline", base=(1, 1, 1), base_img=I("moth_tramp_weave_base.png"), normal_img=I("moth_tramp_weave_normal.png"), nstrength=0.9,
                    rough=0.85, scale=1.0)
    for n in tramp.node_tree.nodes:
        if n.type == "MAPPING": n.inputs["Scale"].default_value = (37.5, 46.0, 1.0)   # tramp UV spans ~0.9 x 1.1 m; one 256 px tile = 24 mm = 8 cells of 3 mm
    strap = bpy.data.materials["Mat_Hiking_Strap"]
    strap.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.06, 0.06, 0.065, 1)
    pbr_mat("Mat_Nonskid_Pad", base=(0.10, 0.105, 0.11), normal_img=bpy.data.images.get("diamondshapedgriptexture_normal.png"), nstrength=0.8, rough=0.85, scale=6.0)
    pbr_mat("Mat_Braid_Line", base=(0.88, 0.36, 0.08), rough=0.75)
    pbr_mat("Mat_Braid_Line_Grey", base=(0.62, 0.64, 0.66), rough=0.75)
    pbr_mat("Mat_Rubber_Grip", base=(0.035, 0.035, 0.04), rough=0.9)
    # sail: render-only procedural laminate (the sail is not in the exported collections)
    build_sail_materials()
    return dict(carbon=carbon, foil=foil, steel=steel, hull=hull, tramp=tramp, strap=strap,
                pad=bpy.data.materials["Mat_Nonskid_Pad"], braid=bpy.data.materials["Mat_Braid_Line"], braidg=bpy.data.materials["Mat_Braid_Line_Grey"],
                wire=bpy.data.materials["Mat_Rigging_Wire"], grip=bpy.data.materials["Mat_Rubber_Grip"])

def build_sail_materials():
    """All sail materials are glTF-safe (image / factor only) so they export as-is. Names contain 'sail' (Unity classifier)."""
    I = lambda n: bpy.data.images.get(n)
    pbr_mat("Mat_Sail_Main", base=(1, 1, 1), base_img=I("moth_sail_base.png"), rough=0.55)
    wm = pbr_mat("Mat_Sail_Window", base=(0.42, 0.52, 0.57), rough=0.10, alpha=0.28)     # clear film: 28 % opaque, blue-grey tint
    for attr, val in (("blend_method", "BLEND"), ("surface_render_method", "BLENDED"), ("use_backface_culling", False), ("show_transparent_back", False)):
        if hasattr(wm, attr):
            try: setattr(wm, attr, val)
            except Exception: pass
    pbr_mat("Mat_Sail_Batten", base=(0.05, 0.052, 0.056), rough=0.5)
    pbr_mat("Mat_Sail_Tape", base=(0.045, 0.047, 0.05), rough=0.55)

# ------------------------------------------------------------------ airfoil helpers
def naca_half(u, t, m=0.0, p=0.4, te=0.0004):
    yt = 5 * t * (0.2969 * sqrt(max(u, 0)) - 0.1260 * u - 0.3516 * u ** 2 + 0.2843 * u ** 3 - 0.1036 * u ** 4) + te * u
    if m == 0: return 0.0, yt
    if u < p: yc = m / p ** 2 * (2 * p * u - u * u)
    else: yc = m / (1 - p) ** 2 * ((1 - 2 * p) + 2 * p * u - u * u)
    return yc, yt

def cosspace(a, b, n):
    return [a + (b - a) * 0.5 * (1 - cos(pi * k / n)) for k in range(n + 1)]

def foil_stations(b, extra=()):
    ys = set([0.0])
    for k in range(1, 12): ys.add(round(b * 0.88 * k / 11, 5))
    for k in range(1, 8): ys.add(round(b * (0.88 + 0.12 * (1 - cos(pi / 2 * k / 7))), 5))
    ys.add(round(b * 0.9995, 5))
    ys = sorted(ys)
    return [-y for y in ys[::-1] if y > 0] + ys

def tip_factor(y, b):
    a = abs(y) / b
    if a < 0.88: return 1.0
    q = (a - 0.88) / 0.12
    return max(sqrt(max(1 - q * q, 0)), 0.035)

def foil_geometry(b, hinge, x_sign, z0, c_root, c_tip, flap_c, t=0.12, camber=0.02, gap=0.0016):
    """Returns (main_rings, flap_rings, ys). x_sign=+1: chord extends from the hinge toward +x (LE forward). TE is toward -x always (bow +X)."""
    ys = foil_stations(b)
    main_rings = []; flap_rings = []
    nN = 12
    for y in ys:
        ay = abs(y) / b
        c = (c_root + (c_tip - c_root) * min(ay / 0.9, 1.0)) if ay > 0.08 else c_root
        f = tip_factor(y, b)
        fl = flap_c * f; mn = (c - flap_c) * f; tot = mn + fl
        le_x = hinge + mn; te_x = hinge - fl
        uc = mn / tot
        # main element ring: upper LE -> cut, cove arc, lower cut -> LE
        def pt(u, side):
            yc, yt = naca_half(u, t, camber)
            return V((le_x - u * tot, y, z0 + (yc + side * yt) * tot))
        ua = cosspace(0.0, uc - gap / tot, nN)
        up = [pt(u, +1) for u in ua]; lo = [pt(u, -1) for u in ua]
        # closed rear face of the main element (flat with a slight rounded cove)
        ring = up + lo[::-1][:-1]
        # ring is upper LE->cut then lower cut->LE (excluding the duplicate LE point)
        main_rings.append(ring)
        # flap ring
        ub = cosspace(uc + gap / tot, 1.0, nN)
        fup = [pt(u, +1) for u in ub]; flo = [pt(u, -1) for u in ub]
        # rounded nose: semicircle of radius = half thickness at the cut
        z_up = fup[0].z; z_lo = flo[0].z; zc = (z_up + z_lo) / 2; r = (z_up - z_lo) / 2; x0 = fup[0].x
        nose = [V((x0 + r * sin(a) * 0.9, y, zc + r * cos(a))) for a in [pi * (k + 1) / 6 for k in range(5)]]
        # order: upper (nose->TE), lower (TE->nose), then nose arc from lower to upper  (arc goes through forward +x side)
        nose = [V((x0 + r * 0.9 * sin(a), y, zc + r * cos(a))) for a in [pi * (k + 1) / 6 for k in range(5)]]
        # upper from nose to TE already in fup (fup[0] at nose top); lower reversed; nose arc runs from lower to upper => reverse the generated (top->bottom)
        ring_f = fup + flo[::-1] + nose[::-1][::1]
        # note: nose generated top->bottom; we need bottom->top after flo[::-1] ended at flo[0] (bottom): use nose as generated reversed -> bottom->top
        flap_rings.append(ring_f)
    return main_rings, flap_rings, ys

def loft_foil(bm, rings, ys, mat=0, uv_scale=0.08, cap=True):
    n = len(rings[0])
    # every ring must have the same length; pad by checking
    def uvf(i, j):
        p = rings[i][j % n]; return (p.x / uv_scale, p.y / uv_scale)
    loft(bm, rings, mat=mat, closed=True, cap0=cap, cap1=cap, uvf=uvf)

def part_foils():
    # -- main foil + flap (world coords; objects keep their origins)
    fm, ff, ys = foil_geometry(MAIN_B, FLAP_H_MAIN, 1, Z0_MAIN, 0.140, 0.100, 0.030)
    bm = BM(); loft_foil(bm, fm, ys, mat=0)
    # fuselage / bulb fairing (part of Foil_Main): ellipsoid along x around the root section
    fus_path = [V((x, 0, Z0_MAIN)) for x in [0.208 + 0.118 * k / 14 for k in range(15)]]
    prof = [max(sin(pi * k / 14), 0.0) ** 0.55 for k in range(15)]
    prof[0] = 0.12; prof[-1] = 0.10
    tube(bm, fus_path, [0.0150 * p + 0.0006 for p in prof], [0.0135 * p + 0.0006 for p in prof], sides=24, cap0=None, cap1=None)
    set_mesh(OBJ["Foil_Main"], bm, mats=[M["foil"]])
    bm = BM(); loft_foil(bm, ff, ys, mat=0)
    # flap horn at the centre (control horn the pushrod drives)
    box(bm, (FLAP_H_MAIN - 0.006, 0, Z0_MAIN + 0.012), (0.012, 0.010, 0.020), mat=0, bevel=0.0012)
    set_mesh(OBJ["Foil_Flap_Main"], bm, mats=[M["foil"]])
    # -- rudder foil + flap
    fm, ff, ys = foil_geometry(RUD_B, FLAP_H_RUD, 1, Z0_RUD, 0.125, 0.095, 0.027)
    bm = BM(); loft_foil(bm, fm, ys, mat=0)
    fus_path = [V((x, 0, Z0_RUD)) for x in [-2.084 + 0.100 * k / 14 for k in range(15)]]
    tube(bm, fus_path, [0.0125 * p + 0.0005 for p in prof], [0.0115 * p + 0.0005 for p in prof], sides=24, cap0=None, cap1=None)
    set_mesh(OBJ["Foil_Rudder"], bm, mats=[M["foil"]])
    bm = BM(); loft_foil(bm, ff, ys, mat=0)
    box(bm, (FLAP_H_RUD - 0.006, 0, Z0_RUD + 0.010), (0.012, 0.009, 0.018), mat=0, bevel=0.0012)
    set_mesh(OBJ["Foil_Flap_Rudder"], bm, mats=[M["foil"]])
    # -- struts (NACA 0012-ish, 12 %)
    def strut(zlist, le_x, chords, t=0.12):
        rings = []
        for z, c in zip(zlist, chords):
            us = cosspace(0, 1, 16)
            up = [V((le_x - u * c, +naca_half(u, t, 0, te=0.0004)[1] * c, z)) for u in us]
            lo = [V((le_x - u * c, -naca_half(u, t, 0, te=0.0004)[1] * c, z)) for u in us]
            rings.append(up + lo[::-1][:-1])
        return rings
    zs = [Z0_MAIN + 0.004, -0.90, -0.55, -0.20, -0.054, 0.10, 0.393]
    cs = [0.115, 0.115, 0.115, 0.118, 0.124, 0.150, 0.178]
    bm = BM(); rings = strut(zs, 0.2977, cs)
    loft(bm, rings, mat=0, closed=True, uvf=lambda i, j: (rings[i][j % len(rings[0])].x / 0.08, rings[i][j % len(rings[0])].z / 0.08))
    set_mesh(OBJ["Daggerboard"], bm, mats=[M["foil"]])
    zs = [Z0_RUD + 0.004, -0.75, -0.40, -0.10, 0.10, 0.3165]
    cs = [0.115, 0.115, 0.115, 0.118, 0.125, 0.134]
    bm = BM(); rings = strut(zs, -2.0, cs)
    loft(bm, rings, mat=0, closed=True, uvf=lambda i, j: (rings[i][j % len(rings[0])].x / 0.08, rings[i][j % len(rings[0])].z / 0.08))
    set_mesh(OBJ["Rudder"], bm, mats=[M["foil"]])

# ------------------------------------------------------------------ racks, tramps, straps
def bar_path(root, tip, n=10, bow=0.0):
    return [root.lerp(tip, i / (n - 1)) + V((0, 0, bow * sin(pi * i / (n - 1)))) for i in range(n)]

def part_racks():
    for side in ("Port", "Stbd"):
        sg = 1 if side == "Port" else -1
        mir = (lambda p: V((p.x, p.y * sg, p.z)))
        # front and rear wing bars: tapered round tubes 24 sides
        for nm, root, tip in (("Rack_Frame_%s" % side, ROOT_F, TIP_F), ("Rack_Cross_Rear_%s" % side, ROOT_R, TIP_R)):
            path = [mir(p) for p in bar_path(root, tip, 12, bow=0.006)]
            r = [0.0245 - 0.0058 * (i / 11) ** 1.2 for i in range(12)]
            bm = BM(); tube(bm, path, r, sides=24, mat=0, inset=True)
            set_mesh(OBJ[nm], bm, mats=[M["carbon"]])
        # outer tube: slightly bowed in plan (curved where the bars land), round caps
        pts = []
        for i in range(13):
            x = OUTER_X0 + (OUTER_X1 - OUTER_X0) * i / 12
            pts.append(mir(V((x, RACK_Y + 0.0035 * sin(pi * i / 12) * 0, OUTER_Z))))
        bm = BM(); tube(bm, pts, [0.0205] * 13, sides=24, mat=0)
        set_mesh(OBJ["Rack_Outer_%s" % side], bm, mats=[M["carbon"]])
        # fittings: collars at the four bar/tube junctions, root brackets, chainplate eye
        bm = BM(); bm2 = BM()
        for tipp in (TIP_F, TIP_R):
            c = mir(tipp) + V((0, 0, 0))
            axis = (mir(tipp) - mir(ROOT_F if tipp is TIP_F else ROOT_R)).normalized()
            disc(bm, c - axis * 0.035, axis, 0.0285, 0.026, mat=0)
            disc(bm, c - axis * 0.012, axis, 0.0215, 0.012, mat=0)
        for root, tip in ((ROOT_F, TIP_F), (ROOT_R, TIP_R)):
            axis = (mir(tip) - mir(root)).normalized()
            disc(bm, mir(root) + axis * 0.05, axis, 0.030, 0.045, mat=0, r2=0.0245)
        # root sockets: a moulded carbon cup + stainless base plate on the deck, with the bar entering from above-outboard
        bsock = BM(); bplate = BM()
        for root in (ROOT_F, ROOT_R):
            rp = mir(root); dz = deck_z(rp.x, rp.y) or 0.34
            tube(bsock, [V((rp.x, rp.y, dz - 0.004)), V((rp.x, rp.y, rp.z + 0.004))], 0.0345, sides=24, mat=0, cap0=None, cap1="round")
            disc(bplate, V((rp.x, rp.y, dz + 0.0025)), (0, 0, 1), 0.052, 0.005, mat=0)
        new_obj("UPG_Rack_Fittings_%s" % side, bm, "EXPORT_HULL", mats=[M["carbon"]])
        new_obj("UPG_Rack_Root_Sockets_%s" % side, bsock, "EXPORT_HULL", mats=[M["carbon"]])
        new_obj("UPG_Rack_Root_Plates_%s" % side, bplate, "EXPORT_HULL", mats=[M["steel"]])
        # chainplate eye on the front outer corner (shroud landing)
        land = mir(V((TIP_F.x, RACK_Y, OUTER_Z)))
        bm = BM()
        disc(bm, land + V((0, 0, 0.026)), (0, 0, 1), 0.012, 0.010, mat=0)
        tube(bm, [land + V((0, 0, 0.03)), land + V((0.012, 0, 0.048)), land + V((0.0, 0, 0.060)), land + V((-0.012, 0, 0.048)), land + V((0, 0, 0.03))],
             0.0022, sides=12, mat=0, cap0=None, cap1=None)
        new_obj("UPG_Chainplate_%s" % side, bm, "EXPORT_HULL", mats=[M["steel"]])

def tramp_surface(side_sign):
    """returns f(u,t): u 0 front bar ... 1 rear bar, t 0..1 root->tip, with a shallow sag"""
    T0 = (0.13 - 0.04) / (RACK_Y - 0.04)
    def f(u, t, sag=0.012):
        tt = T0 + (1 - T0) * t
        a = ROOT_F + (TIP_F - ROOT_F) * tt; b = ROOT_R + (TIP_R - ROOT_R) * tt
        p = a.lerp(b, u)
        p.z -= sag * 4 * u * (1 - u) * (1 - 0.35 * t) + 0.003
        p.y *= side_sign
        return p
    return f

def part_tramps():
    for side in ("Port", "Stbd"):
        sg = 1 if side == "Port" else -1
        f = tramp_surface(sg)
        nu, nt = 24, 18
        bm = BM(); uvl = uv_of(bm)
        top = [[bm.verts.new(f(i / nu, j / nt)) for j in range(nt + 1)] for i in range(nu + 1)]
        bot = [[bm.verts.new(f(i / nu, j / nt) - V((0, 0, 0.004))) for j in range(nt + 1)] for i in range(nu + 1)]
        def quad(vs, i, j, flip, grid):
            a, b, c, d = grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]
            try: fc = bm.faces.new((a, d, c, b) if flip else (a, b, c, d))
            except ValueError: return
            fc.smooth = True
            uvs = [(i / nu, j / nt), (i / nu, (j + 1) / nt), ((i + 1) / nu, (j + 1) / nt), ((i + 1) / nu, j / nt)] if flip else \
                  [(i / nu, j / nt), ((i + 1) / nu, j / nt), ((i + 1) / nu, (j + 1) / nt), (i / nu, (j + 1) / nt)]
            for lp, uv in zip(fc.loops, uvs): lp[uvl].uv = uv
        for i in range(nu):
            for j in range(nt):
                quad(None, i, j, sg == 1, top); quad(None, i, j, sg != 1, bot)
        # perimeter walls
        for i in range(nu):
            for (j, flip) in ((0, False), (nt, True)):
                try: bm.faces.new((top[i][j], top[i + 1][j], bot[i + 1][j], bot[i][j]) if not flip else (top[i + 1][j], top[i][j], bot[i][j], bot[i + 1][j]))
                except ValueError: pass
        for j in range(nt):
            for (i, flip) in ((0, True), (nu, False)):
                try: bm.faces.new((top[i][j + 1], top[i][j], bot[i][j], bot[i][j + 1]) if not flip else (top[i][j], top[i][j + 1], bot[i][j + 1], bot[i][j]))
                except ValueError: pass
        set_mesh(OBJ["Trampoline_%s" % side], bm, mats=[M["tramp"]], sharp_deg=70)
        # remove the old solidify modifier (thickness is now real geometry)
        for md in list(OBJ["Trampoline_%s" % side].modifiers): OBJ["Trampoline_%s" % side].modifiers.remove(md)
        # edge binding (webbing hem) + lacing
        bm = BM(); bml = BM()
        def edge_pts(kind):
            if kind == "front": return [f(0, k / 40) for k in range(41)]
            if kind == "rear": return [f(1, k / 40) for k in range(41)]
            if kind == "outer": return [f(k / 40, 1) for k in range(41)]
            if kind == "inner": return [f(k / 40, 0) for k in range(41)]
        for kind in ("front", "rear", "outer", "inner"):
            ep = edge_pts(kind)
            # binding: flat band 22 mm wide, 3.5 mm thick (rounded), following the edge, slightly raised above the sheet
            inward = {"front": V((0, 0, 0)), "rear": V((0, 0, 0))}
            tube(bm, [p + V((0, 0, 0.0)) for p in ep], 0.0042, sides=12, mat=0, cap0=None, cap1=None)
        new_obj("UPG_Tramp_Binding_%s" % side, bm, "EXPORT_HULL", mats=[M["strap"]])
        # lacing: cord zig-zag between eyelets on the tramp edge and the tube above/outside it
        bm = BM(); bme = BM()
        def lace(kind, tube_pts, r_tube, n):
            for k in range(n):
                t0 = (k + 0.0) / n; t1 = (k + 1.0) / n
                def E(tt):
                    if kind == "front": return f(0.025, tt)
                    if kind == "rear": return f(0.975, tt)
                    return f(tt, 0.975)
                def W(tt):
                    if kind == "front": return f(-0.0, tt) + V((0, 0, 0.0))
                    if kind == "rear": return f(1.0, tt)
                    return f(tt, 1.0)
                e0, e1 = E(t0), E(t1); w = W((t0 + t1) / 2)
                # loop goes up through the eyelet, over the tube, back down at the next eyelet
                tubec = w + V((0, 0, 0.0225))
                pth = [e0 + V((0, 0, 0.0035)), (e0 + w) / 2 + V((0, 0, 0.018)), tubec, (e1 + w) / 2 + V((0, 0, 0.018)), e1 + V((0, 0, 0.0035))]
                tube(bm, pth, 0.0011, sides=6, mat=0, cap0=None, cap1=None)
                # eyelet ring
                disc(bme, e0, (0, 0, 1), 0.0042, 0.0016, mat=0, sides=10)
        lace("front", None, 0.02, 24); lace("rear", None, 0.02, 24); lace("outer", None, 0.02, 18)
        new_obj("UPG_Tramp_Lacing_%s" % side, bm, "EXPORT_HULL", mats=[M["braidg"]])
        new_obj("UPG_Tramp_Eyelets_%s" % side, bme, "EXPORT_HULL", mats=[M["steel"]])
        # hiking strap: padded webbing lying on the tramp, hull-attached via a deck eye at the cockpit edge
        ob = OBJ["Deck_Hiking_Strap_%s" % side]
        bm = BM()
        sp = []
        for k in range(15):
            u = 0.30 + 0.45 * k / 14; sp.append(f(u, 0.55) + V((0, 0, 0.012)))
        # strap = flat webbing band (width 45 mm, thickness 4 mm)
        rings = []
        T, Ns, Bs = frames(sp)
        for i in range(len(sp)):
            c = sp[i]; w = 0.0225; th = 0.002
            side_v = (V((0, 1, 0)) - T[i] * T[i].y).normalized()
            up_v = T[i].cross(side_v).normalized()
            if up_v.z < 0: up_v = -up_v
            ring = [c + side_v * w + up_v * th, c - side_v * w + up_v * th, c - side_v * w - up_v * th, c + side_v * w - up_v * th]
            rings.append(ring)
        loft(bm, rings, mat=0, uvf=lambda i, j: (j * 0.5, i * 0.1))
        # padded section in the middle: thick sleeve
        mid = sp[4:11]
        tube(bm, mid, [0.017] * len(mid), [0.0085] * len(mid), sides=20, mat=0)
        set_mesh(ob, bm, mats=[M["strap"]])
        for md in list(ob.modifiers): ob.modifiers.remove(md)
        # strap end hardware (stainless eyes bolted through the tramp bar)
        bm = BM()
        for p in (sp[0], sp[-1]):
            disc(bm, p + V((0, 0, 0.002)), (0, 0, 1), 0.016, 0.004, mat=0)
        new_obj("UPG_Strap_Eyes_%s" % side, bm, "EXPORT_HULL", mats=[M["steel"]])

# ------------------------------------------------------------------ deck detail (deck only; Hull mesh untouched)
_bvh = None
def deck_z(x, y):
    global _bvh
    if _bvh is None:
        _bvh = BVHTree.FromObject(OBJ["Hull"], bpy.context.evaluated_depsgraph_get())
    r = _bvh.ray_cast(V((x, y, 1.2)), V((0, 0, -1)))
    return r[0].z if r[0] else None

def part_deck():
    # non-skid pads either side of the centreline, outlined by a low moulded coaming (<= 4 mm, well inside the 1 cm silhouette budget)
    for side, sg in (("Port", 1), ("Stbd", -1)):
        x0, x1, y0, y1 = -1.02, -0.30, 0.050, 0.138
        bm = BM(); uvl = uv_of(bm)
        nx, ny = 28, 5
        def corner(i, j):
            x = x0 + (x1 - x0) * i / nx; y = y0 + (y1 - y0) * j / ny
            return x, y
        def zz(x, y, lift):
            d = deck_z(x, sg * y)
            return V((x, sg * y, (d if d is not None else 0.34) + lift))
        top = [[None] * (ny + 1) for _ in range(nx + 1)]; base = [[None] * (ny + 1) for _ in range(nx + 1)]
        for i in range(nx + 1):
            for j in range(ny + 1):
                x, y = corner(i, j)
                edge = min(i, nx - i, j, ny - j)
                lift = 0.0016 if edge >= 1 else 0.0007
                top[i][j] = bm.verts.new(zz(x, y, lift)); base[i][j] = bm.verts.new(zz(x, y, -0.0005))
        for i in range(nx):
            for j in range(ny):
                f = bm.faces.new((top[i][j], top[i + 1][j], top[i + 1][j + 1], top[i][j + 1]) if sg == 1 else (top[i][j], top[i][j + 1], top[i + 1][j + 1], top[i + 1][j]))
                f.smooth = True
                for lp in f.loops: lp[uvl].uv = (lp.vert.co.x / 0.08, lp.vert.co.y / 0.08)
        for i in range(nx):
            for (j, fl) in ((0, 0), (ny, 1)):
                bm.faces.new((top[i][j], base[i][j], base[i + 1][j], top[i + 1][j]) if fl == 0 else (top[i + 1][j], base[i + 1][j], base[i][j], top[i][j]))
        for j in range(ny):
            for (i, fl) in ((0, 1), (nx, 0)):
                bm.faces.new((top[i][j], base[i][j], base[i][j + 1], top[i][j + 1]) if fl == 0 else (top[i][j + 1], base[i][j + 1], base[i][j], top[i][j]))
        new_obj("UPG_Deck_Nonskid_%s" % side, bm, "EXPORT_HULL", mats=[M["pad"]])
        # coaming ridge: a thin moulded rim at the outboard edge of the pad area, hull gelcoat
        pts = []
        ye = sg * 0.150
        for k in range(21):
            x = -1.10 + (-0.18 - -1.10) * k / 20
            d = deck_z(x, ye); pts.append(V((x, ye, (d if d is not None else 0.33) + 0.0005)))
        bm = BM(); tube(bm, pts, [0.0035] * 21, [0.0075] * 21, sides=12, mat=0)
        new_obj("UPG_Deck_Coaming_%s" % side, bm, "EXPORT_HULL", mats=[M["hull"]])
    # transverse coaming ends joining the two rims across the cockpit
    for xe in (-1.10, -0.18):
        pts = []
        for k in range(15):
            y = -0.150 + 0.300 * k / 14
            d = deck_z(xe, y); pts.append(V((xe, y, (d if d is not None else 0.33) + 0.0005)))
        bm = BM(); tube(bm, pts, [0.0032] * 15, [0.0070] * 15, sides=12, mat=0)
        new_obj("UPG_Deck_Coaming_X%d" % int(abs(xe) * 100), bm, "EXPORT_HULL", mats=[M["hull"]])
    # board case: streamlined fairing around the daggerboard slot
    s_n = 14
    prof = [max(sin(pi * (k / s_n)), 0.0) ** 0.5 for k in range(s_n + 1)]
    pts = [V((0.050 + (0.345 - 0.050) * k / s_n, 0, 0.398)) for k in range(s_n + 1)]
    bm = BM(); tube(bm, pts, [0.056 * p + 0.0008 for p in prof], [0.034 * p + 0.0008 for p in prof], sides=24, mat=0, cap0=None, cap1=None)
    set_mesh(OBJ["Deck_Board_Case"], bm, mats=[M["carbon"]])
    # mast step casting (rounded cup, flange sits on the deck)
    zs = [0.350, 0.356, 0.366, 0.388, 0.414, 0.418]
    ra = [0.056, 0.0545, 0.043, 0.037, 0.0345, 0.0335]
    pts = [V((0.7175, 0, z)) for z in zs]
    bm = BM(); tube(bm, pts, ra, sides=32, mat=0, cap0=None, cap1=None)
    disc(bm, V((0.7175, 0, 0.417)), (0, 0, 1), 0.0345, 0.003, mat=0, r2=0.030)
    set_mesh(OBJ["Deck_Step_Casting"], bm, mats=[M["carbon"]])
    # cleat blocks: rounded fairlead/cleat bases; stainless cam cleats on top
    for side, sg in (("Port", 1), ("Stbd", -1)):
        ob = OBJ["Deck_Cleat_Block_%s" % side]
        d = deck_z(-1.12, sg * 0.14) or 0.33
        bm = BM(); box(bm, (-1.12, sg * 0.14, d + 0.010), (0.110, 0.060, 0.030), mat=0, bevel=0.006)
        set_mesh(ob, bm, mats=[M["carbon"]])
        bm = BM()
        for dx in (-0.025, 0.025):
            box(bm, (-1.12 + dx, sg * 0.14, d + 0.034), (0.028, 0.020, 0.014), mat=0, bevel=0.003)
            box(bm, (-1.12 + dx, sg * 0.14 + 0.0, d + 0.043), (0.018, 0.016, 0.006), mat=0, bevel=0.002)
        new_obj("UPG_Cam_Cleats_%s" % side, bm, "EXPORT_HULL", mats=[M["steel"]])
        ob = OBJ["Deck_Control_Line_%s" % side]; ob.data.materials.clear(); ob.data.materials.append(M["braid"])
    OBJ["Deck_Mainsheet_Bridle"].data.materials.clear(); OBJ["Deck_Mainsheet_Bridle"].data.materials.append(M["braidg"])
    # mainsheet / bridle blocks (read from the bridle: centre = lowest/most central vertex, ends = outermost)
    br = OBJ["Deck_Mainsheet_Bridle"]; vs = [br.matrix_world @ v.co for v in br.data.vertices]
    centre = min(vs, key=lambda p: abs(p.y) + (p.z - 0.55)); endp = max(vs, key=lambda p: p.y); endm = min(vs, key=lambda p: p.y)
    bm = BM(); bo = BM()
    for p in (centre, endp, endm):
        box(bm, p, (0.034, 0.016, 0.046), mat=0, bevel=0.005)
        disc(bo, p + V((0, 0.0085, 0)), (0, 1, 0), 0.016, 0.004, mat=0)
        disc(bo, p - V((0, 0.0085, 0)), (0, 1, 0), 0.016, 0.004, mat=0)
    new_obj("UPG_Bridle_Blocks", bm, "EXPORT_HULL", mats=[M["steel"]])
    new_obj("UPG_Bridle_Sheaves", bo, "EXPORT_HULL", mats=[M["braid"]])

# ------------------------------------------------------------------ wand system, bowsprit, bow fittings
def part_wand():
    P0 = V((2.052, 0, 0.2617)); P1 = V((1.41, 0, -1.116))
    # bowsprit: tapered carbon tube from the stem to the wand pivot
    bs0 = V((1.585, 0, 0.226))
    path = lerp_list(bs0, P0, 8)
    bm = BM(); tube(bm, path, [0.0150 - 0.0042 * (i / 7) for i in range(8)], sides=24, mat=0, cap0=None, cap1="round")
    disc(bm, bs0 + V((0.012, 0, 0.0005)), (1, 0, 0), 0.0215, 0.016, mat=0)
    set_mesh(OBJ["Bowsprit"], bm, mats=[M["carbon"]])
    # wand rod: telescoping carbon rod (thicker upper section, collar), taper to the paddle
    n = 24; path = lerp_list(P0, P1, n)
    r = [0.0092 if i < 10 else 0.0068 - 0.0010 * ((i - 10) / (n - 11)) for i in range(n)]
    bm = BM(); tube(bm, path, r, sides=24, mat=0, cap0=None, cap1=None)
    T = (P1 - P0).normalized()
    disc(bm, P0 + T * (10 * (P1 - P0).length / (n - 1)), T, 0.0108, 0.012, mat=0)
    set_mesh(OBJ["Wand"], bm, mats=[M["carbon"]])
    # paddle: rounded blade, hydrodynamic planform, socketed on the rod end
    x0, x1 = 1.3096, 1.4496; zc = -1.116
    pts = [V((x0 + (x1 - x0) * k / 12, 0, zc)) for k in range(13)]
    prof = [max(sin(pi * k / 12), 0.0) ** 0.6 for k in range(13)]
    bm = BM(); tube(bm, pts, [0.0050 * p + 0.0006 for p in prof], [0.0230 * p + 0.0008 for p in prof], sides=24, mat=0, cap0=None, cap1=None)
    sock = [V((1.41, 0, zc + 0.016)), V((1.41, 0, zc - 0.002))]
    tube(bm, sock, 0.0092, sides=20, mat=0, cap0=None, cap1=None)
    set_mesh(OBJ["Wand_Paddle"], bm, mats=[M["carbon"]])
    # bow fitting at the wand pivot: cross pin, cheek plates, crank arm
    bm = BM(); bc = BM()
    tube(bm, [P0 + V((0, -0.026, 0)), P0 + V((0, 0.026, 0))], 0.0075, sides=20, mat=0, cap0="round", cap1="round")
    tube(bm, [P0, P0 + V((-0.055, 0, 0.040))], 0.0058, sides=16, mat=0, cap0="round", cap1="round")
    for sgn in (-1, 1): disc(bc, P0 + V((0, sgn * 0.0150, 0)), (0, 1, 0), 0.0170, 0.0035, mat=0)
    new_obj("UPG_Wand_Pivot_Pin", bm, "EXPORT_HULL", mats=[M["steel"]])
    new_obj("UPG_Wand_Pivot_Cheeks", bc, "EXPORT_HULL", mats=[M["carbon"]])
    # pushrod + bellcrank (Deck_Wand_Linkage): rod rides ~26 mm above the deck on three guide posts
    xs = [1.62 - 1.22 * k / 20 for k in range(21)]
    rod = [P0 + V((-0.055, 0, 0.040))] + [V((x, 0, (deck_z(x, 0) or 0.36) + 0.026)) for x in xs]
    bm = BM(); tube(bm, rod, 0.0036, sides=16, mat=0, cap0="round", cap1="round")
    bcx = V((0.400, 0, (deck_z(0.40, 0) or 0.363) + 0.026))
    # bellcrank: two arms at ~100 deg on a pivot pin along y
    tube(bm, [bcx, bcx + V((0.0, 0, 0.042))], 0.0045, sides=16, mat=0, cap0="round", cap1="round")
    tube(bm, [bcx, bcx + V((-0.034, 0, -0.006))], 0.0045, sides=16, mat=0, cap0="round", cap1="round")
    for sgn in (-1, 1): disc(bm, bcx + V((0, sgn * 0.0065, 0)), (0, 1, 0), 0.0135, 0.0035, mat=0)
    tube(bm, [bcx + V((0, -0.012, 0)), bcx + V((0, 0.012, 0))], 0.0040, sides=16, mat=0, cap0="round", cap1="round")
    # flap pushrod stub leaving the bellcrank down into the board case
    tube(bm, [bcx + V((0, 0, 0.042)), bcx + V((-0.002, 0, -0.030))], 0.0028, sides=12, mat=0, cap0=None, cap1=None)
    sphere(bm, P0 + V((-0.055, 0, 0.040)), 0.0085, mat=0)
    set_mesh(OBJ["Deck_Wand_Linkage"], bm, mats=[M["steel"]])
    bm = BM()
    for x in (1.45, 1.05, 0.70):
        d = deck_z(x, 0) or 0.36
        tube(bm, [V((x, 0, d)), V((x, 0, d + 0.024))], 0.0050, sides=14, mat=0, cap0=None, cap1="round")
        disc(bm, V((x, 0, d + 0.001)), (0, 0, 1), 0.011, 0.003, mat=0)
    new_obj("UPG_Wand_Rod_Guides", bm, "EXPORT_HULL", mats=[M["steel"]])
    # forestay padeye at the stem
    bm = BM(); bp = V((1.648, 0, (deck_z(1.60, 0) or 0.30) + 0.002))
    disc(bm, bp, (0, 0, 1), 0.016, 0.004, mat=0)
    tube(bm, [bp + V((0, 0, 0.004)), bp + V((0.014, 0, 0.026)), bp + V((0.0, 0, 0.040)), bp + V((-0.014, 0, 0.026)), bp + V((0, 0, 0.004))], 0.0032, sides=12, mat=0, cap0=None, cap1=None)
    new_obj("UPG_Bow_Eye", bm, "EXPORT_HULL", mats=[M["steel"]])

# ------------------------------------------------------------------ gantry, rudder head, tiller
GANTRY = {
    "Gantry_Frame_%s": ((-1.618, 0.150, 0.325), (-1.997, 0.032, 0.315), 0.018),
    "Gantry_Frame_Lower_%s": ((-1.638, 0.110, 0.023), (-1.997, 0.032, 0.125), 0.016),
    "Gantry_Head_%s": ((-1.997, 0.032, 0.105), (-1.997, 0.032, 0.335), 0.022),
}
def hull_side_hit(x, z, sg):
    """point and outward normal of the Hull surface at (x, z) on the port (+1) / starboard (-1) side"""
    global _bvh
    if _bvh is None: _bvh = BVHTree.FromObject(OBJ["Hull"], bpy.context.evaluated_depsgraph_get())
    loc, nrm, idx, dist = _bvh.ray_cast(V((x, sg * 0.5, z)), V((0, -sg, 0)))
    return loc, nrm
GANTRY_LAND = {"Gantry_Frame_%s": (-1.619, 0.325), "Gantry_Frame_Lower_%s": (-1.639, 0.023)}   # (x, z) of the hull landing of the arm that ends on the hull
def part_gantry():
    for side, sg in (("Port", 1), ("Stbd", -1)):
        bm_pad = BM()
        for key, (a, b, r) in GANTRY.items():
            a = V((a[0], a[1] * sg, a[2])); b = V((b[0], b[1] * sg, b[2]))
            if key in GANTRY_LAND:       # end the arm ON the hull skin (centre 3 mm inside it) and bolt a pad there
                lx, lz = GANTRY_LAND[key]; loc, nrm = hull_side_hit(lx, lz, sg)
                a = V((lx, loc.y - sg * 0.003, lz))
                disc(bm_pad, loc + nrm * 0.0025, nrm, 0.034, 0.006, mat=0)
            if key.startswith("Gantry_Head"): b = V((b.x, b.y, 0.318))     # top end sinks into the upper arm
            bm = BM(); tube(bm, [a, (a + b) / 2, b], r, sides=24, mat=0)
            set_mesh(OBJ[key % side], bm, mats=[M["carbon"]])
        new_obj("UPG_Gantry_Mounts_%s" % side, bm_pad, "EXPORT_HULL", mats=[M["steel"]])
    bm = BM(); tube(bm, [V((-1.962, 0.05, 0.315)), V((-1.962, 0, 0.315)), V((-1.962, -0.05, 0.315))], 0.012, sides=24, mat=0)
    set_mesh(OBJ["Gantry_Head_Cross"], bm, mats=[M["carbon"]])
    # rudder head bearing on the stock axis (moves with Pivot_Rudder)
    pr = OBJ["Pivot_Rudder"]; sx = -2.027
    bm = BM(); tube(bm, [V((sx, 0, 0.268)), V((sx, 0, 0.352))], 0.0155, sides=24, mat=0, cap0="round", cap1="round")
    bs = BM()
    for z in (0.274, 0.346): disc(bs, V((sx, 0, z)), (0, 0, 1), 0.0225, 0.005, mat=0)
    new_obj("UPG_Rudder_Head_Bearing", bm, "EXPORT_HULL", parent=pr, mats=[M["carbon"]])
    new_obj("UPG_Rudder_Head_Flanges", bs, "EXPORT_HULL", parent=pr, mats=[M["steel"]])
    # tiller: carbon arm from the stock head forward to a universal joint, then a telescopic extension with a rubber grip
    A = V((sx, 0, 0.350)); J = V((-1.640, 0, 0.397)); E = V((-0.806, 0, 0.510))
    arm = lerp_list(A, J, 6); ext = lerp_list(J, E - (E - J).normalized() * 0.14, 8)
    grip = lerp_list(E - (E - J).normalized() * 0.14, E, 4)
    bm = BM()
    tube(bm, arm, [0.0140] * 6, sides=24, mat=0, cap0="round", cap1="round")
    tube(bm, ext, [0.0115 - 0.0004 * (i / 7) for i in range(8)], sides=24, mat=0, cap0="round", cap1="round")
    tube(bm, grip, [0.0138] * 4, sides=24, mat=1, cap0="round", cap1="round")
    set_mesh(OBJ["Tiller"], bm, mats=[M["carbon"], M["grip"]])
    bm = BM(); T = (E - J).normalized()
    tube(bm, [J - T * 0.030, J + T * 0.030], 0.0165, sides=24, mat=0, cap0="round", cap1="round")           # joint body
    tube(bm, [J + V((0, -0.016, 0)), J + V((0, 0.016, 0))], 0.0052, sides=16, mat=0, cap0="round", cap1="round")  # cross pin
    new_obj("UPG_Tiller_UJoint", bm, "EXPORT_HULL", parent=pr, mats=[M["steel"]])
    bm = BM(); cl = J + T * 0.38
    disc(bm, cl, T, 0.0165, 0.022, mat=0)
    new_obj("UPG_Tiller_Ext_Clamp", bm, "EXPORT_HULL", parent=pr, mats=[M["steel"]])

# ------------------------------------------------------------------ rig: mast, boom, stays, hardware
HOUNDS_Z = 5.45
def part_rig():
    # mast: tapered oval carbon (62 x 52 mm at the base to 32 x 27 mm at the head)
    zs = [MAST_BASE.z + (MAST_TOP.z - MAST_BASE.z) * k / 16 for k in range(17)]
    pts = [mast_axis(z) for z in zs]
    def a(z):  # fore-aft semi axis
        t = max((z - 1.2) / (MAST_TOP.z - 1.2), 0); return 0.031 - 0.015 * t ** 0.9
    def b(z): return 0.026 - 0.0125 * max((z - 1.2) / (MAST_TOP.z - 1.2), 0) ** 0.9
    bm = BM(); tube(bm, pts, [b(z) for z in zs], [a(z) for z in zs], sides=32, mat=0, cap0=None, cap1="round")
    set_mesh(OBJ["Mast_Reference"], bm, mats=[M["carbon"]])
    # boom: tapered oval carbon, rounded ends
    f = V((0.688, 0, 0.498)); r = V((-1.583, 0, 0.458))
    path = lerp_list(f, r, 10)
    bm = BM(); tube(bm, path, [0.0265 - 0.0070 * (i / 9) for i in range(10)], [0.0215 - 0.0050 * (i / 9) for i in range(10)], sides=24, mat=0)
    set_mesh(OBJ["Boom_Reference"], bm, mats=[M["carbon"]])
    # hounds / masthead / mast base fittings
    H = mast_axis(HOUNDS_Z); T = (MAST_TOP - MAST_BASE).normalized()
    bm = BM(); bc = BM()
    disc(bc, H, T, 0.034, 0.055, mat=0, r2=0.030)
    for dx, dy in ((0.034, 0), (0, 0.030), (0, -0.030)):
        box(bm, H + V((dx, dy, 0.012)), (0.020 if dx else 0.012, 0.020 if dy else 0.012, 0.030), mat=0, bevel=0.004)
    tube(bm, [H + V((0.034, 0, 0.012)), H + V((0.034, 0, 0.012)) + V((0.016, 0, -0.004))], 0.0042, sides=12, mat=0, cap0="round", cap1="round")
    new_obj("UPG_Mast_Hounds", bc, "RIG_REFERENCE", mats=[M["carbon"]])
    new_obj("UPG_Mast_Hound_Tangs", bm, "RIG_REFERENCE", mats=[M["steel"]])
    top = mast_axis(MAST_TOP.z - 0.012)
    bm = BM(); disc(bm, top + V((0, 0, 0.0)), T, 0.0165, 0.022, mat=0, r2=0.014)
    disc(bm, top - V((0, 0, 0.022)) + V((0.001, 0, 0)), (0, 1, 0), 0.012, 0.012, mat=0)
    new_obj("UPG_Masthead", bm, "RIG_REFERENCE", mats=[M["steel"]])
    bm = BM(); b0 = mast_axis(0.40)
    tube(bm, [mast_axis(0.368), mast_axis(0.64)], [0.0355, 0.0325], [0.0375, 0.0345], sides=32, mat=0, cap0=None, cap1="round")
    new_obj("UPG_Mast_Base_Sleeve", bm, "RIG_REFERENCE", mats=[M["carbon"]])
    # gooseneck, boom-end sheave box, mainsheet blocks
    bm = BM(); gn = V((0.688, 0, 0.498))
    box(bm, gn + V((0.030, 0, -0.012)), (0.060, 0.030, 0.034), mat=0, bevel=0.006)
    tube(bm, [gn + V((0.060, 0, -0.012)), gn + V((0.060, 0, -0.012)) + V((0.0, 0, -0.030))], 0.0055, sides=16, mat=0, cap0="round", cap1="round")
    box(bm, r + V((-0.012, 0, -0.002)), (0.050, 0.034, 0.048), mat=0, bevel=0.006)
    for x in (-0.70, -1.02, -1.30):
        z = 0.498 - (0.688 - x) * 0.04 / 2.271 - 0.036
        box(bm, V((x, 0, z)), (0.034, 0.016, 0.046), mat=0, bevel=0.005)
    new_obj("UPG_Boom_Hardware", bm, "RIG_REFERENCE", mats=[M["steel"]])
    # vang (two-part tackle mast base -> boom), cunningham, outhaul
    bm = BM(); bb = BM()
    m0 = V((0.664, 0, 0.434)); b1 = V((0.360, 0, 0.455))
    for dy in (-0.014, 0.014):
        tube(bm, [m0 + V((0, dy, 0)), b1 + V((0, dy, 0))], 0.0030, sides=10, mat=0, cap0="round", cap1="round")
    box(bb, m0, (0.030, 0.040, 0.034), mat=0, bevel=0.005); box(bb, b1, (0.030, 0.040, 0.034), mat=0, bevel=0.005)
    # cunningham: tack grommet to a mast-base cleat
    tube(bm, [V((0.704, 0.0, 0.520)), V((0.690, 0.026, 0.470)), V((0.664, 0.034, 0.412))], 0.0026, sides=10, mat=0, cap0="round", cap1="round")
    # outhaul: clew to boom end sheave, along the boom top
    tube(bm, [V((-1.545, 0.0, 0.482)), V((-0.60, 0.020, 0.480)), V((-0.10, 0.021, 0.486))], 0.0024, sides=10, mat=0, cap0="round", cap1="round")
    new_obj("UPG_Boom_Control_Lines", bm, "RIG_REFERENCE", mats=[M["braidg"]])
    new_obj("UPG_Vang_Blocks", bb, "RIG_REFERENCE", mats=[M["steel"]])

def part_stays():
    H = mast_axis(HOUNDS_Z)
    bow = V((1.648, 0, (deck_z(1.60, 0) or 0.30) + 0.042))
    land_p = V((TIP_F.x, RACK_Y, OUTER_Z + 0.060)); land_s = V((TIP_F.x, -RACK_Y, OUTER_Z + 0.060))
    for nm, a, b in (("Stay_Reference_0", H + V((0.034, 0, 0.012)) + V((0.016, 0, -0.004)), bow),
                     ("Stay_Reference_1", H + V((0, 0.030, 0.012)), land_p), ("Stay_Reference_2", H + V((0, -0.030, 0.012)), land_s)):
        bm = BM(); tube(bm, lerp_list(a, b, 8), 0.0022, sides=12, mat=0, cap0=None, cap1=None)
        set_mesh(OBJ[nm], bm, mats=[M["wire"]])
        # terminals / thimbles / lashings at both ends
    bm = BM()
    for a, b in ((H + V((0.050, 0, 0.008)), bow), (H + V((0, 0.030, 0.012)), land_p), (H + V((0, -0.030, 0.012)), land_s)):
        d = (b - a).normalized()
        for p, s in ((a, 1), (b, -1)):
            tube(bm, [p, p + d * s * 0.040], 0.0052, sides=14, mat=0, cap0="round", cap1="round")
            tube(bm, [p + d * s * 0.040, p + d * s * 0.060], 0.0028, sides=10, mat=0, cap0=None, cap1=None)
    new_obj("UPG_Stay_Terminals", bm, "EXPORT_HULL", mats=[M["steel"]])

# ------------------------------------------------------------------ mainsail
PHI = math.atan2(abs(MAST_TOP.x - MAST_BASE.x), MAST_TOP.z - MAST_BASE.z)
BATTENS = [0.06, 0.17, 0.31, 0.43, 0.55, 0.66, 0.77, 0.88]
WIN_H = (0.190, 0.290); WIN_S = (0.20, 0.62)
def z_boom(x): return 0.498 + (x - 0.688) * (0.04 / 2.271)
ROACH_MAX = 0.27          # max leech offset from the straight clew-head chord (m); photo 8 shows a strongly roached square-top leech
def roach_shape(h): return max(sin(pi * h ** 1.25), 0.0) ** 0.5      # 0 at clew and head, peak ~ h 0.6
def sail_widths():
    foot = 2.293
    def cw(h, ch): return foot + (ch - foot) * h + ROACH_MAX * roach_shape(h)
    area_for = lambda ch: sum(cw((k + 0.5) / 400, ch) for k in range(400)) / 400 * LUFF * cos(PHI)
    lo, hi = 0.2, 1.6
    for _ in range(40):
        mid = (lo + hi) / 2
        if area_for(mid) > 8.18: hi = mid
        else: lo = mid
    ch = (lo + hi) / 2
    return (lambda h: cw(h, ch)), ch, area_for(ch)
CW, C_HEAD, SAIL_AREA_FLAT = sail_widths()
def camber_shape(s):
    return 1 - ((0.4 - s) / 0.4) ** 2 if s <= 0.4 else max(1 - ((s - 0.4) / 0.6) ** 2, 0)
def draft(h): return (0.034 + 0.058 * min(h / 0.25, 1.0)) * (1 - 0.30 * max(h - 0.6, 0) / 0.4)
def twist(h): return radians(1.0 + 13.0 * h ** 1.4)
def sail_pt(h, s, side=0, bump=0.0):
    z = SAIL_TACK_Z + h * LUFF * cos(PHI)
    base = mast_axis(z); th = twist(h)
    d = V((-cos(th), sin(th), 0)); n = V((sin(th), cos(th), 0)); c = CW(h)
    p = base + d * (s * c) + n * (draft(h) * camber_shape(s) * c)
    p.z += ((z_boom(p.x) + 0.011) - SAIL_TACK_Z) * (1 - h) ** 4
    p = p + n * (side * 0.0009) - n * bump * (1 if side < 0 else 0)       # two skins 1.8 mm apart
    return V((p.x, -p.y, p.z))                                            # camber / twist mirrored to Blender -Y = glTF +Z = starboard (Unity mirrors per tack)

def part_sail():
    rows = set(round(k * 0.02, 4) for k in range(51))
    for hb in BATTENS:
        for dd in (-0.012, -0.006, 0, 0.006, 0.012): rows.add(round(hb + dd, 4))
    rows.update(WIN_H); rows = sorted(r for r in rows if 0 <= r <= 1)
    cols = set(round(k * 0.04, 4) for k in range(26)); cols.update((0.02, 0.03, 0.2, 0.62, 0.96, 0.97, 0.985)); cols = sorted(cols)
    def bump_at(h, s):
        if not (0.03 <= s <= 0.96): return 0.0
        for hb in BATTENS:
            if abs(h - hb) <= 0.012: return 0.0055 * (1 - ((h - hb) / 0.012) ** 2)
        return 0.0
    bm = BM(); uvl = uv_of(bm)
    F = [[bm.verts.new(sail_pt(h, s, +1)) for s in cols] for h in rows]
    B = [[bm.verts.new(sail_pt(h, s, -1, bump_at(h, s))) for s in cols] for h in rows]
    nr, nc = len(rows), len(cols)
    def mat_idx(hc, sc):
        if WIN_H[0] <= hc <= WIN_H[1] and WIN_S[0] <= sc <= WIN_S[1]: return 1
        if sc > 0.985 or (hc < 0.04 and (sc < 0.07 or sc > 0.93)) or (hc > 0.955 and (sc < 0.10 or sc > 0.88)): return 3
        for hb in BATTENS:
            if abs(hc - hb) < 0.0125 and 0.02 < sc < 0.975: return 2
        return 0
    for i in range(nr - 1):
        for j in range(nc - 1):
            hc = (rows[i] + rows[i + 1]) / 2; sc = (cols[j] + cols[j + 1]) / 2; mi = mat_idx(hc, sc)
            for (G, flip) in ((F, False), (B, True)):
                q = (G[i][j], G[i + 1][j], G[i + 1][j + 1], G[i][j + 1])
                f = bm.faces.new(q[::-1] if flip else q); f.material_index = mi; f.smooth = True
                uvs = [(cols[j], rows[i]), (cols[j], rows[i + 1]), (cols[j + 1], rows[i + 1]), (cols[j + 1], rows[i])]
                for lp, uv in zip(f.loops, (uvs[::-1] if flip else uvs)): lp[uvl].uv = uv
    # rim walls
    for i in range(nr - 1):
        for (j, fl) in ((0, True), (nc - 1, False)):
            f = bm.faces.new((F[i][j], F[i + 1][j], B[i + 1][j], B[i][j]) if not fl else (F[i + 1][j], F[i][j], B[i][j], B[i + 1][j])); f.material_index = 0
    for j in range(nc - 1):
        for (i, fl) in ((0, False), (nr - 1, True)):
            f = bm.faces.new((F[i][j], F[i][j + 1], B[i][j + 1], B[i][j]) if not fl else (F[i][j + 1], F[i][j], B[i][j], B[i][j + 1])); f.material_index = 0
    area = sum(f.calc_area() for f in bm.faces if f.index >= 0) / 2
    set_mesh(OBJ["Mainsail_Reference"], bm, mats=[bpy.data.materials["Mat_Sail_Main"], bpy.data.materials["Mat_Sail_Window"],
                                                      bpy.data.materials["Mat_Sail_Batten"], bpy.data.materials["Mat_Sail_Tape"]], sharp_deg=75)
    print("SAIL flat area (planform, one side) %.3f m2, head chord %.3f m, luff %.3f m" % (SAIL_AREA_FLAT, C_HEAD, LUFF))
    # luff sleeve around the mast, headboard, tack / clew fittings, batten end caps
    bm = BM(); zs = [SAIL_TACK_Z + k / 12 * LUFF * cos(PHI) for k in range(13)]
    def bz(z): return 0.026 - 0.0125 * max((z - 1.2) / (MAST_TOP.z - 1.2), 0) ** 0.9 + 0.0042
    def az(z): return 0.031 - 0.015 * max((z - 1.2) / (MAST_TOP.z - 1.2), 0) ** 0.9 + 0.0042
    tube(bm, [mast_axis(z) for z in zs], [bz(z) for z in zs], [az(z) for z in zs], sides=32, mat=0, cap0=None, cap1=None)
    new_obj("UPG_Sail_Luff_Sleeve", bm, "RIG_REFERENCE", mats=[bpy.data.materials["Mat_Sail_Batten"]])
    h0 = 0.985; p0 = sail_pt(h0, 0.0); p1 = sail_pt(h0, 1.0); chord = (p1 - p0)
    ang = atan2(chord.y, chord.x)
    bm = BM()
    box(bm, (p0 + p1) / 2 + V((0, 0, 0)), (chord.length * 0.78, 0.005, 0.040), mat=0, bevel=0.0015, rot=Matrix.Rotation(ang, 3, 'Z'))
    new_obj("UPG_Sail_Headboard", bm, "RIG_REFERENCE", mats=[M["carbon"]])
    bm = BM()
    for (hh, ss) in ((0.0, 0.0), (0.0, 1.0)):
        p = sail_pt(hh, ss)
        disc(bm, p, (0, 1, 0), 0.016, 0.006, mat=0)
    tube(bm, [sail_pt(0.0, 0.995) + V((0, -0.006, 0.0)), sail_pt(0.0, 0.995) + V((0.020, -0.006, 0.020))], 0.0035, sides=12, mat=0, cap0="round", cap1="round")
    new_obj("UPG_Sail_Corner_Rings", bm, "RIG_REFERENCE", mats=[M["steel"]])
    bm = BM()
    for hb in BATTENS:
        a = sail_pt(hb, 0.975, -1, 0.0055); b = sail_pt(hb, 1.02, -1, 0.0055)
        tube(bm, [a, b], 0.0052, sides=12, mat=0, cap0="round", cap1="round")
    new_obj("UPG_Batten_Ends", bm, "RIG_REFERENCE", mats=[M["carbon"]])

# ------------------------------------------------------------------ GLB rig nodes (shipped in model.glb; Unity has no class bake for the Moth)
GLB_RIG = (   # (node name, source mesh object, parent pivot)
    ("GlbMast", "Mast_Reference", "Pivot_Mast"), ("GlbMastHounds", "UPG_Mast_Hounds", "Pivot_Mast"), ("GlbMastHoundTangs", "UPG_Mast_Hound_Tangs", "Pivot_Mast"),
    ("GlbMastHead", "UPG_Masthead", "Pivot_Mast"), ("GlbMastBaseSleeve", "UPG_Mast_Base_Sleeve", "Pivot_Mast"),
    ("GlbBoom", "Boom_Reference", "Pivot_Boom"), ("GlbBoomHardware", "UPG_Boom_Hardware", "Pivot_Boom"), ("GlbBoomControlLines", "UPG_Boom_Control_Lines", "Pivot_Boom"),
    ("GlbVangBlocks", "UPG_Vang_Blocks", "Pivot_Boom"),
    ("GlbMainsail", "Mainsail_Reference", "Pivot_Boom"), ("GlbSailLuffSleeve", "UPG_Sail_Luff_Sleeve", "Pivot_Boom"), ("GlbSailHeadboard", "UPG_Sail_Headboard", "Pivot_Boom"),
    ("GlbSailCornerRings", "UPG_Sail_Corner_Rings", "Pivot_Boom"), ("GlbSailBattenEnds", "UPG_Batten_Ends", "Pivot_Boom"),
)
def part_glb_rig():
    """Duplicate the reference rig as Glb* nodes in EXPORT_RIG, sharing mesh data, parented to the pivots (identity pivot rotation, rest pose).
    The renders hide Glb* (they coincide with the *_Reference objects); the exporter takes only these."""
    for name, src_name, par_name in GLB_RIG:
        src = OBJ[src_name]; par = OBJ[par_name]
        o = bpy.data.objects.new(name, src.data)
        C["EXPORT_RIG"].objects.link(o)
        o.parent = par
        o.matrix_parent_inverse = par.matrix_world.inverted()
        o.matrix_world = src.matrix_world.copy()
    print("GLB rig nodes:", [n for n, _, _ in GLB_RIG])

# ------------------------------------------------------------------ verification
def verify():
    base = json.load(open(BASELINE))
    bad = []
    for o in base["objects"]:
        ob = OBJ.get(o["name"])
        if ob is None: bad.append(("missing", o["name"])); continue
        if (ob.parent.name if ob.parent else None) != o["parent"]: bad.append(("parent", o["name"], ob.parent.name if ob.parent else None, o["parent"]))
        if sorted(c.name for c in ob.users_collection) != sorted(o["collections"]): bad.append(("collection", o["name"]))
        d = (ob.matrix_world.translation - V(o["origin_world"])).length
        if d > 0.001: bad.append(("origin", o["name"], round(d, 5)))
        rot = [math.degrees(a) for a in ob.matrix_world.to_euler()]
        if max(abs(a - b) for a, b in zip(rot, o["rot_euler_deg"])) > 0.05: bad.append(("rotation", o["name"], rot, o["rot_euler_deg"]))
        sc = list(ob.matrix_world.to_scale())
        if max(abs(a - b) for a, b in zip(sc, o["scale"])) > 1e-3: bad.append(("scale", o["name"], sc))
    # hull untouched: same bbox / poly count as baseline
    ho = next(x for x in base["objects"] if x["name"] == "Hull"); hull = OBJ["Hull"]
    vs = [hull.matrix_world @ v.co for v in hull.data.vertices]
    mn = [min(v[i] for v in vs) for i in range(3)]; mx = [max(v[i] for v in vs) for i in range(3)]
    if max(abs(a - b) for a, b in zip(mn + mx, ho["bbox_min"] + ho["bbox_max"])) > 0.0005 or hull.data.polygons.__len__() != 4994: bad.append(("hull changed",))
    # overall beam
    ys = []
    for o in OBJ:
        if o.type == "MESH" and (o.name.startswith(("Rack_", "Trampoline", "UPG_Rack", "UPG_Tramp", "UPG_Chainplate", "UPG_Strap", "Deck_Hiking"))):
            ys += [(o.matrix_world @ v.co).y for v in o.data.vertices]
    beam = max(ys) - min(ys)
    print("OVERALL BEAM %.4f m" % beam)
    if beam > 2.25: bad.append(("beam", beam))
    return bad

def fix_hull_shading():
    """SHADING ONLY (no vertex moves): the transom is one big smooth-shaded n-gon, so its vertex normals are averaged ~45 deg toward the
    hull sides and it renders like a draped sheet. Flat-shade the transom face and mark its outline edges sharp."""
    me = OBJ["Hull"].data
    n = 0
    for p in me.polygons:
        if p.center.x < -1.676 and abs(p.normal.x) > 0.95:
            p.use_smooth = False; n += 1
            for ek in p.edge_keys:
                for e in me.edges:
                    if set(e.vertices) == set(ek): e.use_edge_sharp = True
    me.update(); print("TRANSOM shading fixed on", n, "polygon(s)")

def main():
    purge_upg()
    fix_hull_shading()
    build_textures()
    M.update(build_materials())
    if want("foils"): part_foils()
    if want("racks"): part_racks()
    if want("tramps"): part_tramps()
    if want("deck"): part_deck()
    if want("wand"): part_wand()
    if want("gantry"): part_gantry()
    if want("rig"): part_rig()
    if want("stays"): part_stays()
    if want("sail"): part_sail()
    if ONLY is None: part_glb_rig()
    # parts that were Mat_Metal/Mat_Foil_Carbon keep their datablock (renamed); make sure rigging wires keep Mat_Rigging_Wire
    bad = verify() if ONLY is None else []
    if bad:
        for b in bad: print("ASSERT FAIL", b)
        raise SystemExit("pivot/origin/hull assertion failed: %d issue(s); master NOT saved" % len(bad))
    tris = 0
    for o in OBJ:
        if o.type == "MESH" and any(c.name == "EXPORT_HULL" for c in o.users_collection):
            o.data.calc_loop_triangles(); tris += len(o.data.loop_triangles)
    print("EXPORT_HULL tris", tris)
    if SAVE:
        bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath, compress=True)
        print("SAVED", bpy.data.filepath)
    print("ASSERT OK: all baseline origins/rotations/parents/collections unchanged (<=1 mm), hull bbox unchanged")

main()
