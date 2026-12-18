"""18ft Skiff materials pass (idempotent). Runs LAST in the chain (after edit_hull_detail.py).

blender -b <in.blend> -P edit_materials.py -- <out.blend>

Changes no geometry and no transforms. It rebuilds the node tree of every Mat_* the parts use, by exact name, as glTF-safe
Principled BSDF materials: image textures wired straight in (base colour, ORM -> roughness G / metallic B / occlusion R, normal,
alpha), per-texture Mapping nodes (exported as KHR_texture_transform) for tiling, Coat for clearcoat. No procedural nodes: every
pattern is baked to an image in ArtSource/blend/_pbr/skiff_*.png (regenerated, deterministic). Existing moth_* / library maps in
_pbr are reused where the weave or finish is the same.
The only slot changes are the obviously-wrong ones listed in SLOT_FIXES (reported as @@SLOTFIX). Names stay Unity-keyword safe
(BoatMaterialDetails.Classify): gelcoat/hull -> Gelcoat, carbon -> Carbon, foil -> Foil, tramp/rope/wire -> None, stainless -> Metal.
"""
import os
import sys

import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
PBR = os.path.normpath(os.path.join(HERE, "..", "_pbr"))
TEXDIR = os.path.join(HERE, "textures")
ARGV = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = ARGV[0] if ARGV and not ARGV[0].startswith("--") else None

# (object, slot material to replace) -> Mat_ to assign. Bowsprit and bobstay strut are black carbon spars (Grant: black carbon wings/spars).
SLOT_FIXES = (("Bowsprit", "Mat_Hull_Paint", "Mat_Carbon_Twill"), ("Bob_Strut", "Mat_Hull_Paint", "Mat_Carbon_Twill"))


# ---------------------------------------------------------------- image helpers
def _scene_fmt(fmt, rgba):
    s = bpy.context.scene.render.image_settings
    s.file_format = fmt
    s.color_mode = "RGBA" if rgba else "RGB"
    if fmt == "JPEG":
        s.quality = 88
    if fmt == "PNG":
        s.compression = 90
    return s


def save_img(name, arr, srgb=True, fmt="PNG"):
    """Write float array (h,w,3|4) to _pbr/<name>, load it as an image datablock named <name>."""
    h, w = arr.shape[:2]
    rgba = arr.shape[2] == 4
    if not rgba:
        arr = np.concatenate([arr, np.ones((h, w, 1))], axis=2)
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    img = bpy.data.images.new(name, w, h, alpha=rgba)
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(np.ascontiguousarray(np.clip(arr, 0, 1), dtype=np.float32).ravel())
    if rgba:
        img.alpha_mode = "STRAIGHT"
    path = os.path.join(PBR, name)
    _scene_fmt(fmt, rgba)
    img.save_render(path)
    img.filepath_raw = path
    img.file_format = fmt
    img.source = "FILE"
    img.reload()
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    return img


def load_img(path, name=None, srgb=True):
    name = name or os.path.basename(path)
    img = bpy.data.images.get(name)
    if img is None or os.path.normcase(bpy.path.abspath(img.filepath)) != os.path.normcase(path):
        if img:
            bpy.data.images.remove(img)
        img = bpy.data.images.load(path, check_existing=False)
        img.name = name
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    return img


def height_to_normal(h, strength=2.0):
    gx = np.roll(h, -1, 1) - np.roll(h, 1, 1)
    gy = np.roll(h, -1, 0) - np.roll(h, 1, 0)
    n = np.stack([-gx * strength, -gy * strength, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * 0.5 + 0.5


def blur_fft(a, sx, sy):
    h, w = a.shape
    fx = np.fft.fftfreq(w)[None, :]
    fy = np.fft.fftfreq(h)[:, None]
    k = np.exp(-2 * (np.pi ** 2) * ((sx * fx) ** 2 + (sy * fy) ** 2))
    return np.real(np.fft.ifft2(np.fft.fft2(a) * k))


# ---------------------------------------------------------------- UV density (to tile textures at real-world size)
def export_objects():
    seen = {}
    for c in bpy.data.collections:
        if c.name.startswith("EXPORT"):
            for o in c.all_objects:
                if o.type == "MESH":
                    seen[o.name] = o
    return list(seen.values())


def uv_density(mat_name):
    """Area-weighted median |grad u|, |grad v| in UV units per metre over every face using the material."""
    gu, gv, ar = [], [], []
    for o in export_objects():
        me = o.data
        uv = me.uv_layers.active
        if uv is None:
            continue
        idx = [i for i, m in enumerate(me.materials) if m and m.name == mat_name]
        if not idx:
            continue
        for p in me.polygons:
            if p.material_index not in idx or len(p.vertices) < 3:
                continue
            ls = list(p.loop_indices)
            vs = [me.vertices[me.loops[l].vertex_index].co for l in ls[:3]]
            us = [uv.data[l].uv for l in ls[:3]]
            e1, e2 = vs[1] - vs[0], vs[2] - vs[0]
            n = e1.cross(e2)
            if n.length < 1e-10 or e1.length < 1e-6:
                continue
            x = e1.normalized()
            y = n.normalized().cross(x)
            P = np.array([[e1.dot(x), e1.dot(y)], [e2.dot(x), e2.dot(y)]])
            U = np.array([[us[1][0] - us[0][0], us[1][1] - us[0][1]], [us[2][0] - us[0][0], us[2][1] - us[0][1]]])
            try:
                J = np.linalg.solve(P, U)
            except np.linalg.LinAlgError:
                continue
            gu.append(np.hypot(J[0, 0], J[1, 0]))
            gv.append(np.hypot(J[0, 1], J[1, 1]))
            ar.append(p.area)
    if not ar:
        return 1.0, 1.0
    ar = np.array(ar)

    def wmed(a):
        a = np.array(a)
        i = np.argsort(a)
        c = np.cumsum(ar[i])
        return float(a[i][np.searchsorted(c, c[-1] / 2)])

    return max(wmed(gu), 1e-3), max(wmed(gv), 1e-3)


def tile_scale(mat_name, tile_m):
    """Mapping scale giving one texture tile = tile_m metres on the surface (tile_m = (u, v) or one number)."""
    tu, tv = (tile_m, tile_m) if not isinstance(tile_m, (tuple, list)) else tile_m
    gu, gv = uv_density(mat_name)
    return (1.0 / (tu * gu), 1.0 / (tv * gv))


# ---------------------------------------------------------------- texture bake (numpy -> _pbr/skiff_*.png)
def build_textures():
    rng = np.random.default_rng(1812)
    T = {}
    # --- 18ft rack net: keep the existing diamond mesh alpha (it matches the rack UVs); dark grey line colour, thread tone
    src = os.path.join(TEXDIR, "tex_18ft-skiff_tramp_mesh_basecolor.png")
    src_img = bpy.data.images.load(src, check_existing=False)
    w, h = src_img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    src_img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    alpha = (px[..., 3] > 0.5).astype(np.float32)
    bpy.data.images.remove(src_img)
    tone = np.full((h, w), 0.105)   # flat: keeps the PNG small; thread relief comes from the normal map
    T["net_base"] = save_img("skiff_net_base.png", np.stack([tone, tone, tone * 1.04, alpha], -1))
    # --- sail laminate base maps (non-tiling; U chord luff->leech, V height foot->head). Subtle panel seams and film streaks only.
    for tag, SW, SH, lum, seam_gain in (("main", 512, 1536, 0.21, 0.012), ("jib", 512, 1024, 0.40, 0.012)):
        yy, xx = np.mgrid[0:SH, 0:SW]
        u = xx / (SW - 1)
        v = yy / (SH - 1)
        s1 = blur_fft(rng.standard_normal((SH, SW)), 0.7, 14.0)
        s1 /= np.abs(s1).max() + 1e-6
        s2 = blur_fft(rng.standard_normal((SH, SW)), 12.0, 0.7)
        s2 /= np.abs(s2).max() + 1e-6
        blot = blur_fft(rng.standard_normal((SH, SW)), 26.0, 26.0)
        blot /= np.abs(blot).max() + 1e-6
        sb = lum + 0.005 * s1 + 0.003 * s2 + 0.006 * blot
        # panel seams: lines fanning from the clew (u=1, v=0)
        ang = np.arctan2(v * 5.0, (1 - u) * 2.0 + 0.02)
        seam = np.abs(((ang / (np.pi / 2)) * (6.0 if tag == "main" else 4.0)) % 1.0 - 0.5)
        sb = np.where(seam > 0.494, sb + seam_gain, sb)
        sb = np.where((u < 0.008) | (v < 0.005) | (v > 0.995), sb + seam_gain, sb)
        T["sail_" + tag] = save_img("skiff_sail_%s_base.jpg" % tag, np.stack([sb * 0.98, sb, sb * 1.03], -1), fmt="JPEG")
    # --- sail scrim / fibre detail: tileable, 16 x 16 cells per tile. Square scrim yarns plus fine fibre noise.
    N, C = 512, 16
    yy, xx = np.mgrid[0:N, 0:N]
    fx = (xx / N * C) % 1.0
    fy = (yy / N * C) % 1.0
    yarn = np.maximum(np.sin(np.pi * np.clip(fx * 1.0, 0, 1)) ** 6, np.sin(np.pi * np.clip(fy * 1.0, 0, 1)) ** 6)
    yarn = np.where((np.minimum(fx, 1 - fx) < 0.12) | (np.minimum(fy, 1 - fy) < 0.12), 1.0, 0.0)
    yarn = blur_fft(yarn, 1.6, 1.6)
    fib = blur_fft(rng.standard_normal((N, N)), 0.8, 6.0)
    fib /= np.abs(fib).max() + 1e-6
    hgt = 0.7 * yarn / (yarn.max() + 1e-6) + 0.05 * fib
    T["scrim_n"] = save_img("skiff_sail_scrim_normal.png", height_to_normal(hgt, 5.0), srgb=False)
    rough = 0.50 + 0.04 * (yarn / (yarn.max() + 1e-6)) + 0.01 * fib
    T["scrim_orm"] = save_img("skiff_sail_scrim_orm.png", np.stack([np.ones((N, N)), np.clip(rough, 0.3, 0.7), np.zeros((N, N))], -1), srgb=False)
    # --- deck non-skid: moulded stipple (tileable)
    st = blur_fft(rng.standard_normal((N, N)), 1.2, 1.2)
    st /= st.std() + 1e-9
    T["deck_n"] = save_img("skiff_deck_stipple_normal.png", height_to_normal(st * 0.02, 14.0), srgb=False)
    rd = 0.62 + 0.05 * st + 0.02 * blur_fft(rng.standard_normal((N, N)), 20, 20) / 0.02
    rd = np.clip(rd, 0.45, 0.80)
    T["deck_orm"] = save_img("skiff_deck_orm.png", np.stack([np.ones((N, N)), rd, np.zeros((N, N))], -1), srgb=False)
    return T



# ---------------------------------------------------------------- UV density equalisation (UV data only; no geometry)
UV_TILE_M = {"Mat_Carbon_Twill": 0.12, "Mat_Stainless": 0.10, "Mat_Nonskid": 0.14, "Mat_Rubber": 0.12, "Mat_Foil_Composite": 0.12}
UV_SKIP_OBJECTS = {"Hull"}   # livery layout; sails / tramp / rope / wire are not in UV_TILE_M so they are never touched


def equalise_uvs():
    """Scale each UV island of the tiled materials uniformly (about its min corner) so 1 UV unit = tile metres on the surface.
    Orientation and island layout are kept. An island that wraps a tube (extent ~1.0 in u or v) gets an integer factor (>=1) so the
    weave stays seamless around the tube."""
    rep = []
    for o in export_objects():
        if o.name in UV_SKIP_OBJECTS:
            continue
        me = o.data
        uvl = me.uv_layers.active
        if uvl is None:
            continue
        tile = {i: UV_TILE_M[m.name] for i, m in enumerate(me.materials) if m and m.name in UV_TILE_M}
        if not tile:
            continue
        uv = np.empty(len(me.loops) * 2, dtype=np.float64)
        uvl.data.foreach_get("uv", uv)
        uv = uv.reshape(-1, 2)
        polys = [p for p in me.polygons if p.material_index in tile]
        parent = list(range(len(polys)))

        def find(a):
            while parent[a] != a:
                parent[a] = parent[parent[a]]
                a = parent[a]
            return a
        seen = {}
        for fi, p in enumerate(polys):
            for l in p.loop_indices:
                key = (me.loops[l].vertex_index, p.material_index, round(uv[l, 0] * 1e4), round(uv[l, 1] * 1e4))
                if key in seen:
                    ra, rb = find(fi), find(seen[key])
                    if ra != rb:
                        parent[ra] = rb
                else:
                    seen[key] = fi
        isl = {}
        for fi in range(len(polys)):
            isl.setdefault(find(fi), []).append(fi)
        n_changed = 0
        ks = []
        for fis in isl.values():
            loops = [l for fi in fis for l in polys[fi].loop_indices]
            a3 = sum(polys[fi].area for fi in fis)
            ua = 0.0
            for fi in fis:
                ls = list(polys[fi].loop_indices)
                q = uv[ls]
                x, y = q[:, 0], q[:, 1]
                ua += abs(np.dot(x, np.roll(y, -1)) - np.dot(y, np.roll(x, -1))) / 2
            if a3 < 1e-8 or ua < 1e-12:
                continue
            dens = (ua / a3) ** 0.5
            k = (1.0 / tile[polys[fis[0]].material_index]) / dens
            q = uv[loops]
            ext = q.max(0) - q.min(0)
            if ((np.abs(ext - np.round(ext)) < 0.03) & (np.round(ext) >= 1)).any():   # integer extent = wraps a tube
                k = max(1.0, float(round(k)))
            if abs(k - 1.0) < 0.02:
                continue
            org = q.min(0)
            uv[loops] = org + (q - org) * k
            n_changed += 1
            ks.append(k)
        if n_changed:
            uvl.data.foreach_set("uv", uv.ravel())
            me.update()
            rep.append((o.name, len(isl), n_changed, float(np.median(ks))))
    for r in rep:
        print("@@UVEQ %-24s islands=%3d scaled=%3d median_k=%.2f" % r)
    return rep


# ---------------------------------------------------------------- material builder
GLTF_GROUP = None


def glb_group():
    global GLTF_GROUP
    g = bpy.data.node_groups.get("glTF Material Output")
    if g is None:
        g = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
        g.interface.new_socket("Occlusion", in_out="INPUT", socket_type="NodeSocketFloat")
    GLTF_GROUP = g
    return g


def pbr_mat(name, base=(0.5, 0.5, 0.5), rough=0.5, metal=0.0, base_img=None, base_map=None, normal_img=None, normal_map=None,
            nstrength=1.0, orm_img=None, orm_map=None, coat=None, alpha_img=None, alpha_map=None, transmission=0.0,
            sheen=0.0, double_sided=None, ior=None):
    """Rebuild material <name> in place (keeps its users). *_map = (scale_u, scale_v) Mapping per texture (KHR_texture_transform)."""
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.location = (600, 0)
    b = nt.nodes.new("ShaderNodeBsdfPrincipled")
    b.location = (300, 0)
    nt.links.new(b.outputs["BSDF"], out.inputs["Surface"])
    b.inputs["Base Color"].default_value = (*base, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if ior:
        b.inputs["IOR"].default_value = ior
    if coat:
        b.inputs["Coat Weight"].default_value = coat[0]
        b.inputs["Coat Roughness"].default_value = coat[1]
    if transmission:
        b.inputs["Transmission Weight"].default_value = transmission
    if sheen:
        b.inputs["Sheen Weight"].default_value = sheen
    tc = None
    y = [300]

    def tex(img, cs, mapping):
        nonlocal tc
        if tc is None:
            tc = nt.nodes.new("ShaderNodeTexCoord")
            tc.location = (-900, 0)
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = img
        t.image.colorspace_settings.name = cs
        t.extension = "REPEAT"
        t.interpolation = "Linear"
        t.location = (-300, y[0])
        y[0] -= 280
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.location = (-600, t.location[1])
        mp.inputs["Scale"].default_value = (mapping[0], mapping[1], 1.0) if mapping else (1, 1, 1)
        nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])
        nt.links.new(mp.outputs["Vector"], t.inputs["Vector"])
        return t

    if base_img is not None:
        t = tex(base_img, "sRGB", base_map)
        nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    if normal_img is not None:
        t = tex(normal_img, "Non-Color", normal_map)
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.location = (0, -250)
        nm.inputs["Strength"].default_value = nstrength
        nt.links.new(t.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    if orm_img is not None:
        t = tex(orm_img, "Non-Color", orm_map)
        sp = nt.nodes.new("ShaderNodeSeparateColor")
        sp.location = (0, -520)
        nt.links.new(t.outputs["Color"], sp.inputs["Color"])
        nt.links.new(sp.outputs["Green"], b.inputs["Roughness"])
        nt.links.new(sp.outputs["Blue"], b.inputs["Metallic"])
        b.inputs["Roughness"].default_value = 1.0
        b.inputs["Metallic"].default_value = 1.0
        g = nt.nodes.new("ShaderNodeGroup")
        g.node_tree = glb_group()
        g.location = (300, -420)
        nt.links.new(sp.outputs["Red"], g.inputs["Occlusion"])
    if alpha_img is not None:
        # alpha-masked cut-out: texture alpha -> Greater Than 0.5 -> Alpha (the glTF exporter turns this into alphaMode MASK + cutoff)
        t = tex(alpha_img, "sRGB", alpha_map)
        mt = nt.nodes.new("ShaderNodeMath")
        mt.operation = "GREATER_THAN"
        mt.inputs[1].default_value = 0.5
        mt.location = (100, -700)
        nt.links.new(t.outputs["Alpha"], mt.inputs[0])
        nt.links.new(mt.outputs["Value"], b.inputs["Alpha"])
        for attr, val in (("blend_method", "CLIP"), ("surface_render_method", "DITHERED"), ("alpha_threshold", 0.5)):
            if hasattr(m, attr):
                try:
                    setattr(m, attr, val)
                except Exception:
                    pass
    else:
        for attr, val in (("blend_method", "OPAQUE"), ("surface_render_method", "DITHERED")):
            if hasattr(m, attr):
                try:
                    setattr(m, attr, val)
                except Exception:
                    pass
    if double_sided is not None:
        m.use_backface_culling = not double_sided
    # viewport colour (Solid mode) follows the base
    m.diffuse_color = (*base, 1.0)
    m.roughness = rough
    m.metallic = metal
    return m


def build_materials(T):
    L = lambda n, srgb=False: load_img(os.path.join(PBR, n), srgb=srgb)
    gel_orm = L("moth_gelcoat_orm.png")
    cf_base, cf_n, cf_orm = L("moth_carbon_twill_base.png", True), L("moth_carbon_twill_normal.png"), L("moth_carbon_twill_orm.png")
    ss_n, ss_orm = L("moth_stainless_normal.png"), L("moth_stainless_orm.png")
    rope_n = L("standardrope_normal.png")
    cable_n = L("steelcable_normal.png")
    grip_n = L("diamondshapedgriptexture_normal.png")
    net_n = load_img(os.path.join(TEXDIR, "tex_18ft-skiff_tramp_mesh_normal.png"), srgb=False)
    made = {}

    # Gelcoat / hull: plain white fibreglass, albedo 0.80 (never pure white), glossy with a clearcoat. Roughness blotches + faint
    # polish streaks from the moth gelcoat ORM (no normal map: the moth peel normal reads as lumpy on a 5 m hull sheet), tiled ~1.2 m on the hull (its UV is one stretched sheet) and 1 m on the detail parts.
    hs = tile_scale("Mat_Hull_Paint", 1.2)
    made["Mat_Hull_Paint"] = pbr_mat("Mat_Hull_Paint", base=(0.80, 0.80, 0.79), rough=0.18, orm_img=gel_orm, orm_map=hs,
                                      coat=(1.0, 0.04), double_sided=False)
    gs = tile_scale("Mat_Gelcoat_White", 1.0)
    made["Mat_Gelcoat_White"] = pbr_mat("Mat_Gelcoat_White", base=(0.80, 0.80, 0.79), rough=0.18, orm_img=gel_orm, orm_map=gs,
                                         coat=(1.0, 0.04), double_sided=False)
    # Deck: moulded stipple non-skid, off-white satin (the Honda Marine photo shows a pale grey-white deck)
    ds = tile_scale("Mat_Deck_NonSkid", 0.15)
    made["Mat_Deck_NonSkid"] = pbr_mat("Mat_Deck_NonSkid", base=(0.66, 0.67, 0.66), rough=0.62, orm_img=T["deck_orm"], orm_map=ds,
                                        normal_img=T["deck_n"], normal_map=ds, nstrength=0.3, double_sided=False)
    # Cockpit non-skid pads: mid grey EVA-style diamond grip
    ns = (1.0, 1.0)   # UV equalised to 0.14 m per tile
    made["Mat_Nonskid"] = pbr_mat("Mat_Nonskid", base=(0.30, 0.31, 0.32), rough=0.86, normal_img=grip_n, normal_map=ns, nstrength=0.8,
                                   double_sided=False)
    # Carbon: 2x2 twill (moth map). One 512 px tile = 32 tows; mapping x2 -> 64 tows per UV unit. Coat 1.0 for the glossy clearcoat.
    made["Mat_Carbon_Twill"] = pbr_mat("Mat_Carbon_Twill", base=(1, 1, 1), base_img=cf_base, base_map=(1, 1), normal_img=cf_n, normal_map=(1, 1),
                                        nstrength=0.8, orm_img=cf_orm, orm_map=(1, 1), coat=(1.0, 0.03), double_sided=False)
    # Foils: white/grey wet-sanded composite, glossy
    made["Mat_Foil_Composite"] = pbr_mat("Mat_Foil_Composite", base=(0.74, 0.76, 0.78), rough=0.26, coat=(0.8, 0.04), double_sided=False)
    # Stainless: brushed (moth map)
    made["Mat_Stainless"] = pbr_mat("Mat_Stainless", base=(0.78, 0.79, 0.80), normal_img=ss_n, normal_map=(1, 1), nstrength=0.5,
                                     orm_img=ss_orm, orm_map=(1, 1), double_sided=False)
    # Wire: bright polished stainless rigging wire, 1x19 strand normal around the wire
    made["Mat_Wire_Stainless"] = pbr_mat("Mat_Wire_Stainless", base=(0.88, 0.89, 0.91), rough=0.22, metal=1.0, normal_img=cable_n,
                                          normal_map=(1, 4), nstrength=0.5, double_sided=False)
    # Rope / webbing: dyneema line and webbing in a neutral mid-charcoal grey (photos: grey/black lines and black footstraps on the dark nets), braid normal
    made["Mat_Rope"] = pbr_mat("Mat_Rope", base=(0.13, 0.13, 0.135), rough=0.82, normal_img=rope_n, normal_map=(1, 3), nstrength=0.7,
                                double_sided=True)
    made["Mat_Rubber"] = pbr_mat("Mat_Rubber", base=(0.03, 0.03, 0.032), rough=0.82, double_sided=False)
    # Rack net / tramp: dark mesh, alpha-masked holes (existing diamond UV layout; UV 1 unit ~ 0.64 m, one tile ~ 20 diamonds)
    made["Mat_Tramp_Mesh"] = pbr_mat("Mat_Tramp_Mesh", base=(0.10, 0.10, 0.105), rough=0.78, base_img=T["net_base"], base_map=(1, 1),
                                      normal_img=net_n, normal_map=(1, 1), nstrength=0.8, alpha_img=T["net_base"], alpha_map=(1, 1),
                                      double_sided=True)
    # Sails: laminate / membrane. Base = whole-sail map; normal + ORM = tiled ~1 cm scrim. Slight translucency; no logos.
    for nm, key, tile, base_col, tr in (("Mat_Sail_Main", "sail_main", 0.064, (0.8, 0.8, 0.8), 0.06), ("Mat_Sail_Jib", "sail_jib", 0.064, (0.9, 0.9, 0.9), 0.14)):
        sc = tile_scale(nm, tile)
        made[nm] = pbr_mat(nm, base=base_col, rough=0.5, base_img=T[key], base_map=(1, 1), normal_img=T["scrim_n"], normal_map=sc,
                            nstrength=0.08, orm_img=T["scrim_orm"], orm_map=sc, transmission=tr, double_sided=True)
    made["Mat_Sail_Spinnaker"] = pbr_mat("Mat_Sail_Spinnaker", base=(0.86, 0.86, 0.87), rough=0.6, transmission=0.15, double_sided=True)
    # Tape and battens a shade off the cloth: tape slightly lighter than the main laminate, battens darker and a little glossier
    made["Mat_Sail_Tape"] = pbr_mat("Mat_Sail_Tape", base=(0.10, 0.10, 0.108), rough=0.58, double_sided=True)
    made["Mat_Sail_Batten"] = pbr_mat("Mat_Sail_Batten", base=(0.028, 0.028, 0.031), rough=0.42, double_sided=True)
    return made


def fix_slots():
    fixed = []
    for oname, old, new in SLOT_FIXES:
        o = bpy.data.objects.get(oname)
        nm = bpy.data.materials.get(new)
        if o is None or nm is None:
            continue
        for s in o.material_slots:
            if s.material and s.material.name == old:
                s.material = nm
                fixed.append((oname, old, new))
    return fixed


def purge_images():
    for im in list(bpy.data.images):
        if im.name.startswith("skiff_") and im.users == 0:
            bpy.data.images.remove(im)


def main():
    os.makedirs(PBR, exist_ok=True)
    # drop our own old images (users from the previous run's trees go away when the trees are rebuilt)
    for m in bpy.data.materials:
        if m.name.startswith("Mat_") and m.use_nodes:
            m.node_tree.nodes.clear()
    purge_images()
    fixed = fix_slots()
    equalise_uvs()
    T = build_textures()
    made = build_materials(T)
    for f in fixed:
        print("@@SLOTFIX %s: %s -> %s" % f)
    purge_images()
    # every Mat_* on an exported object must now be defined
    used = {s.material.name for o in export_objects() for s in o.material_slots if s.material}
    missing = sorted(n for n in used if n not in made)
    for n in missing:
        print("@@MISSING material not defined by edit_materials.py: %s" % n)
    for n in sorted(made):
        m = made[n]
        b = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
        imgs = sorted({x.image.name for x in m.node_tree.nodes if x.type == "TEX_IMAGE" and x.image})
        print("@@MAT %-20s users=%2d tex=%s" % (n, m.users, ",".join(imgs) or "-"))
    print("@@MATERIALS defined=%d used_on_export=%d missing=%d" % (len(made), len(used), len(missing)))
    if OUT:
        bpy.ops.wm.save_as_mainfile(filepath=OUT)
        print("@@SAVED " + OUT)


main()
