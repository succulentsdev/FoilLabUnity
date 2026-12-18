"""Nacra 17 materials + procedural texture painting.
Public: make_materials() -> {"livery","deck","hardware","tramp","foil","sock","webbing","rope"};
        apply_hull_livery(mats)  (call after the hull exists: writes the hull UV layer "N17UV" and the livery/deck PNGs).
Names stay as in v6 (Hull_Livery, Deck_NonSkid, Hardware_Carbon, Trampoline_Mesh, Foil_Carbon) + Sock_Mesh, Webbing_Black, Lacing_Rope.

LIVERY = object-space masks. The hull livery and deck images are *painted* (numpy) from object-space coordinates and read back
through a per-polygon planar UV layer "N17UV" (livery: side view x,z in 4 islands = hull side x facing in/out; deck: top view x,y).
So the paint follows whatever the hull tables (SHEER, W_OUT, W_IN, HULL_Y, deck_z) say at build time and the result is plain image
textures: glTF export carries it with no procedural bake (the pipeline's --bake-textures only touches Checker/Voronoi/Noise/Wave nodes).
PNGs are written to textures/ next to this file and referenced by path (made relative to the .blend on save), never packed.
"""
import math
import os

import bpy
import numpy as np

import n17_common as C

HERE = os.path.dirname(os.path.abspath(__file__))
TEX_DIR = os.path.join(HERE, "textures")

# image layouts ------------------------------------------------------------------------
XL, XR = -2.75, 2.75                    # x range painted (5.5 m)
LIV_W, LIV_ISL_H, LIV_N = 4096, 320, 4   # livery: 4 side-view islands stacked in v
ZB, ZT = -0.30, 0.55                    # side-view z range
DECK_W, DECK_H = 4096, 2048
DECK_Y = 1.45                           # deck image covers y in [-DECK_Y, DECK_Y]

WHITE = np.array([0.93, 0.93, 0.92])
NAVY = np.array([0.03, 0.065, 0.21])
BLUE = np.array([0.05, 0.28, 0.72])
BLACK = np.array([0.018, 0.018, 0.020])


def _set(bsdf, names, value):
    for n in names:
        if n in bsdf.inputs:
            bsdf.inputs[n].default_value = value
            return True
    return False


def material(name, rgb, rough=0.5, metal=0.0, coat=0.0, coat_rough=0.08):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    if coat > 0:
        _set(bsdf, ("Coat Weight", "Clearcoat"), coat)
        _set(bsdf, ("Coat Roughness", "Clearcoat Roughness"), coat_rough)
    m.diffuse_color = (*rgb, 1.0)
    return m


def make_materials():
    mats = {
        "livery": material("Hull_Livery", (0.93, 0.93, 0.92), 0.28, coat=0.35, coat_rough=0.05),
        "deck": material("Deck_NonSkid", (0.80, 0.80, 0.81), 0.72),
        "hardware": material("Hardware_Carbon", (0.028, 0.028, 0.032), 0.34, 0.0, coat=0.5, coat_rough=0.06),
        "tramp": material("Trampoline_Mesh", (0.05, 0.05, 0.055), 0.9),
        "foil": material("Foil_Carbon", (0.045, 0.045, 0.05), 0.28, 0.0, coat=0.5, coat_rough=0.06),
        "sock": material("Sock_Mesh", (0.04, 0.04, 0.045), 0.9),
        "webbing": material("Webbing_Black", (0.025, 0.025, 0.028), 0.92),
        "hatch": material("Hatch_White", (0.90, 0.90, 0.89), 0.35),
        "rope": material("Lacing_Rope", (0.05, 0.05, 0.055), 0.85),
    }
    _tex_material(mats["tramp"], "n17_tramp_basecolor.png", "n17_tramp_normal.png", paint_tramp_textures, 0.9, 0.6)
    _tex_material(mats["sock"], "n17_tramp_basecolor.png", "n17_tramp_normal.png", paint_tramp_textures, 0.9, 0.4)
    return mats


# ------------------------------------------------------------------------------ image io
def save_png(name, arr, path, color=True):
    """arr: (H, W, 3|4) float, row 0 = bottom (image v = 0). Writes path and returns the reloaded (file-backed) image."""
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        arr = np.concatenate([arr, np.ones((h, w, 1))], axis=2)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img = bpy.data.images.new(name + "_tmp", w, h, alpha=False)
    img.pixels.foreach_set(np.clip(arr, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    out = bpy.data.images.load(path, check_existing=False)
    out.name = os.path.basename(path)
    out.colorspace_settings.name = "sRGB" if color else "Non-Color"
    return out


def _tex_material(mat, base_png, normal_png, painter, rough, nstrength, uv_name=None):
    """Hook an image (and optional normal map) into mat's Principled BSDF. Paints the PNGs first if missing."""
    bp = os.path.join(TEX_DIR, base_png)
    npth = os.path.join(TEX_DIR, normal_png) if normal_png else None
    if not os.path.exists(bp) or (npth and not os.path.exists(npth)):
        painter()
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    for n in list(nt.nodes):
        if n.type in ("TEX_IMAGE", "NORMAL_MAP", "UVMAP"):
            nt.nodes.remove(n)
    img = bpy.data.images.load(bp, check_existing=True)
    img.colorspace_settings.name = "sRGB"
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img; t.location = (-500, 200)
    if uv_name:
        uv = nt.nodes.new("ShaderNodeUVMap"); uv.uv_map = uv_name; uv.location = (-750, 200)
        nt.links.new(uv.outputs["UV"], t.inputs["Vector"])
    nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = rough
    if npth:
        ni = bpy.data.images.load(npth, check_existing=True)
        ni.colorspace_settings.name = "Non-Color"
        tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = ni; tn.location = (-500, -100)
        if uv_name:
            nt.links.new(uv.outputs["UV"], tn.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = nstrength; nm.location = (-200, -100)
        nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])


# ------------------------------------------------------------------------------ small raster helpers
def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def soft(d, px):
    """Anti-aliased mask from a signed distance-like field d (>0 inside), px = 1 pixel in the same units."""
    return np.clip(d / px + 0.5, 0.0, 1.0)


def mix(a, b, m):
    return a * (1 - m[..., None]) + b * m[..., None]


def convex_mask(X, Z, pts, px):
    """Soft mask of a convex CCW polygon given as (x, z) points."""
    d = np.full(X.shape, 1e9)
    n = len(pts)
    for i in range(n):
        (x0, z0), (x1, z1) = pts[i], pts[(i + 1) % n]
        ex, ez = x1 - x0, z1 - z0
        L = math.hypot(ex, ez)
        d = np.minimum(d, ((X - x0) * ez - (Z - z0) * ex) / -L)
    return soft(d, px)


def numerals(R, Z, r0, z0, H, px, stroke=0.042):
    """Bold '17' in reading space. (r0, z0) = lower-left of the '1'; character height H. Returns soft mask."""
    s = stroke
    w = 0.60 * H
    m = np.zeros(R.shape)
    # '1': stem + flag
    sx = r0 + 0.52 * w
    m = np.maximum(m, convex_mask(R, Z, [(sx, z0), (sx + s, z0), (sx + s, z0 + H), (sx, z0 + H)], px))
    fl = [(sx - 0.34 * w, z0 + H * 0.70), (sx, z0 + H - s * 1.5), (sx, z0 + H), (sx - 0.22 * w, z0 + H * 0.76)]
    m = np.maximum(m, convex_mask(R, Z, fl[::-1], px) if _cross(fl) < 0 else convex_mask(R, Z, fl, px))
    # '7': bar + diagonal
    r7 = r0 + 1.25 * w
    m = np.maximum(m, convex_mask(R, Z, [(r7, z0 + H - s), (r7 + w, z0 + H - s), (r7 + w, z0 + H), (r7, z0 + H)], px))
    dg = [(r7 + 0.12 * w, z0), (r7 + 0.12 * w + s * 1.15, z0), (r7 + w, z0 + H - s * 0.9), (r7 + w - s * 1.15, z0 + H - s * 0.9)]
    m = np.maximum(m, convex_mask(R, Z, dg[::-1], px) if _cross(dg) < 0 else convex_mask(R, Z, dg, px))
    return m


def _cross(p):
    a = 0.0
    for i in range(len(p)):
        x0, y0 = p[i]; x1, y1 = p[(i + 1) % len(p)]
        a += x0 * y1 - x1 * y0
    return a


# ------------------------------------------------------------------------------ livery painting (side view)
def _paint_island(facing_out, flip):
    """One 5.5 m x (ZB..ZT) island in READING space: columns run left->right as the viewer reads. flip = viewed from +y (bow on the left)."""
    W, H = LIV_W, LIV_ISL_H
    r = XL + (np.arange(W) + 0.5) / W * (XR - XL)               # reading coordinate along columns
    x = -r if flip else r                                       # boat x
    z = ZB + (np.arange(H) + 0.5) / H * (ZT - ZB)               # rows bottom -> top
    X, Z = np.meshgrid(x, z)
    R, _ = np.meshgrid(r, z)
    px = (XR - XL) / W
    zs = np.array([C.interp(C.SHEER, float(v)) for v in x])      # gunwale height along the boat
    D = zs[None, :] - Z                                          # depth below the gunwale
    img = np.empty((H, W, 3)); img[:] = WHITE
    # tiny gelcoat grain
    rng = np.random.default_rng(7)
    img *= (1.0 + 0.012 * rng.standard_normal((H, W, 1)))
    ramp = smooth(-0.35, 0.55, X)                                # graphic grows toward the bow
    start = smooth(-0.15, 0.35, X)                                # swoosh tapers to a point amidships
    dn = (0.020 + 0.040 * ramp) * start                          # navy band depth
    gap = 0.010
    db = (0.006 + 0.014 * ramp) * start                          # mid-blue stripe depth
    fwd = X > -0.25
    navy = soft(dn - D, px) * soft(D + 0.03, px) * fwd           # includes a little above the gunwale (fillet)
    blue = soft(D - (dn + gap), px) * soft((dn + gap + db) - D, px) * fwd
    blue2 = soft(D - (dn + gap + db + 0.012), px) * soft((dn + gap + db + 0.012 + 0.005 + 0.005 * ramp) - D, px) * fwd * smooth(0.2, 0.9, X)
    if not facing_out:
        # inboard: thin navy rail only, full graphic only at the stem so the two sides meet at the bow
        stem = smooth(2.15, 2.35, X)
        navy = soft(0.014 + 0.030 * stem - D, px) * soft(D + 0.03, px) * smooth(0.0, 0.6, X)
        blue = blue * stem
        blue2 = blue2 * stem
    img = mix(img, NAVY, np.clip(navy, 0, 1))
    img = mix(img, BLUE, np.clip(blue, 0, 1))
    img = mix(img, np.array([0.30, 0.55, 0.92]), np.clip(blue2, 0, 1) * 0.9)
    if facing_out:
        # bold black "17" on the white below the graphic, forward quarter
        Hn = 0.15
        xc = 0.95
        zc = float(C.interp(C.SHEER, xc)) - 0.26
        m = numerals(R, Z, (-xc if flip else xc) - 0.5 * 1.85 * 0.6 * Hn, zc - 0.5 * Hn, Hn, px)
        img = mix(img, BLACK, np.clip(m, 0, 1))
        # second sail-number-style "17" on the mid-blue near the bow is skipped on purpose (keeps the graphic clean)
    # bottoms stay white; below the keel line is never visible
    return img


def paint_livery():
    arr = np.zeros((LIV_ISL_H * LIV_N, LIV_W, 3))
    # island order (k): 0 stbd/out (viewed from -y), 1 stbd/in (viewed from +y), 2 port/out (+y), 3 port/in (-y)
    spec = [(True, False), (False, True), (True, True), (False, False)]
    cache = {}
    for k, (fo, fl) in enumerate(spec):
        key = (fo, fl)
        if key not in cache:
            cache[key] = _paint_island(fo, fl)
        arr[k * LIV_ISL_H:(k + 1) * LIV_ISL_H] = cache[key]
    return save_png("n17_livery", arr, os.path.join(TEX_DIR, "n17_livery_basecolor.png"))


# ------------------------------------------------------------------------------ deck painting (top view)
def paint_deck():
    W, H = DECK_W, DECK_H
    x = XL + (np.arange(W) + 0.5) / W * (XR - XL)
    y = -DECK_Y + (np.arange(H) + 0.5) / H * (2 * DECK_Y)
    X, Y = np.meshgrid(x, y)
    px = (XR - XL) / W
    wo = np.array([C.interp(C.W_OUT, float(v)) for v in x])[None, :]
    wi = np.array([C.interp(C.W_IN, float(v)) for v in x])[None, :]
    o = np.abs(Y) - C.HULL_Y                                     # + outboard of the hull centreline, - inboard
    t = np.where(o >= 0, o / np.maximum(wo, 1e-3), -o / np.maximum(wi, 1e-3))   # 0 centre .. 1 gunwale
    on_deck = t <= 1.0
    img = np.empty((H, W, 3)); img[:] = WHITE
    rng = np.random.default_rng(11)
    img *= (1.0 + 0.012 * rng.standard_normal((H, W, 1)))
    # --- light-grey non-skid pads aft of the front beam (inboard 85 % / outboard 60 % of the deck, white margin at the gunwale)
    xa, xf = C.X_STERN + 0.10, C.FRONT_BEAM_X - 0.22
    lat_ok = np.where(o >= 0, t <= 0.62, t <= 0.86)
    in_x = (X > xa) & (X < xf)
    rb = C.REAR_BEAM_X
    in_x &= ~((X > rb - 0.12) & (X < rb + 0.12))               # beam crosses the pad
    for s in (1, -1):                                          # daggerboard case head
        d = ((X - C.BOARD_X) / 0.24) ** 2 + ((Y - s * C.BOARD_Y) / 0.075) ** 2
        in_x &= d > 1.0
    pad = (in_x & lat_ok & on_deck).astype(float)
    # soften pad edges by a small box blur
    k = 5
    for _ in range(2):
        pad = (pad + np.roll(pad, k, 0) + np.roll(pad, -k, 0) + np.roll(pad, k, 1) + np.roll(pad, -k, 1)) / 5.0
    # diamond grip: 45 deg grid with ~6 mm pitch
    pitch = 0.0065
    a = (X + Y) / pitch * 2 * math.pi
    b = (X - Y) / pitch * 2 * math.pi
    diam = 0.5 + 0.25 * np.cos(a) + 0.25 * np.cos(b)           # 0..1
    cloud = rng.standard_normal((H, W))
    pad_col = (0.50 + 0.07 * diam[..., None] + 0.012 * cloud[..., None]) * np.array([1.0, 1.01, 1.03])
    img = img * (1 - pad[..., None]) + pad_col * pad[..., None]
    # --- foredeck stays white gelcoat; only a small dark carbon patch right at the stem head
    xp = C.X_STEM_TOP - 0.17
    fm = soft(X - xp, px * 6) * (t <= 0.85) * on_deck
    twill = 0.5 + 0.5 * np.sin((X * 0.8 + Y * 0.6) / 0.0045 * math.pi) * np.sin((X * 0.6 - Y * 0.8) / 0.0045 * math.pi)
    carbon = BLACK[None, None, :] * (0.85 + 0.55 * twill[..., None])
    img = img * (1 - fm[..., None]) + carbon * fm[..., None]
    # nothing outside the deck
    img[~on_deck] = WHITE
    return save_png("n17_deck", img, os.path.join(TEX_DIR, "n17_deck_basecolor.png"))


# ------------------------------------------------------------------------------ trampoline weave
def paint_tramp_textures():
    """Tileable woven mesh: basecolor + normal. One tile = 16 x 16 threads."""
    N, cells = 1024, 16
    uu = (np.arange(N) + 0.5) / N * cells
    X, Y = np.meshgrid(uu, uu)
    i, j = np.floor(X).astype(int), np.floor(Y).astype(int)
    fx, fy = X - i, Y - j
    sgn = np.where((i + j) % 2 == 0, 1.0, -1.0)
    ph = np.sin(np.pi * fy) ** 0.55                              # horizontal thread profile across its width
    pv = np.sin(np.pi * fx) ** 0.55
    hh = ph * (0.62 + 0.38 * sgn * np.sin(np.pi * fx))
    hv = pv * (0.62 - 0.38 * sgn * np.sin(np.pi * fy))
    h = np.maximum(hh, hv)
    # open gap where both threads are thin: darker (see-through to the dark deck below)
    cover = np.clip(np.maximum(ph, pv) * 1.6, 0, 1)
    rng = np.random.default_rng(3)
    fib = 1.0 + 0.10 * np.sin(np.where(hh >= hv, X, Y) * 90.0) + 0.04 * rng.standard_normal((N, N))
    base = (0.020 + 0.085 * h * cover * fib)
    col = np.stack([base, base, base * 1.06], axis=-1)
    save_png("n17_tramp", col, os.path.join(TEX_DIR, "n17_tramp_basecolor.png"))
    # normal from the height field (tileable: np.roll)
    s = 5.0
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * N / cells * 0.5 * 0.012
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * N / cells * 0.5 * 0.012
    nx, ny, nz = -dx * s, -dy * s, np.ones_like(dx)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    nrm = np.stack([nx / ln * 0.5 + 0.5, ny / ln * 0.5 + 0.5, nz / ln * 0.5 + 0.5], axis=-1)
    save_png("n17_tramp_n", nrm, os.path.join(TEX_DIR, "n17_tramp_normal.png"), color=False)


# ------------------------------------------------------------------------------ hull UV + material hookup
def apply_hull_livery(mats):
    """Create hull UV layer N17UV (planar projections, per polygon) and wire the livery + deck images. Call after build_hull."""
    hull = bpy.data.objects.get("Hull")
    if hull is None:
        return
    me = hull.data
    liv_png = os.path.join(TEX_DIR, "n17_livery_basecolor.png")
    deck_png = os.path.join(TEX_DIR, "n17_deck_basecolor.png")
    paint_livery(); paint_deck()          # always repaint: they follow the current hull tables
    for key, png in (("livery", liv_png), ("deck", deck_png)):
        _tex_material(mats[key], os.path.basename(png), None, lambda: None, 0.28 if key == "livery" else 0.72, 0.0, uv_name="N17UV")
        bpy.data.images.load(png, check_existing=True).reload()
    uvl = me.uv_layers.get("N17UV") or me.uv_layers.new(name="N17UV")
    me.uv_layers.active = uvl
    try:
        uvl.active_render = True
    except Exception:
        pass
    slot_name = [m.name if m else "" for m in me.materials]
    verts = me.vertices
    for p in me.polygons:
        pts = [verts[v].co for v in p.vertices]
        cx = sum(q.x for q in pts) / len(pts)
        cy = sum(q.y for q in pts) / len(pts)
        is_deck = slot_name[p.material_index] == mats["deck"].name if p.material_index < len(slot_name) else False
        for li, v in zip(p.loop_indices, p.vertices):
            co = verts[v].co
            if is_deck:
                u = (co.x - XL) / (XR - XL)
                vv = (co.y + DECK_Y) / (2 * DECK_Y)
            else:
                port = cy > 0
                facing_out = abs(cy) > C.HULL_Y
                faces_plus_y = (port == facing_out)             # port/out and stbd/in look toward +y
                k = {(False, True): 0, (False, False): 1, (True, True): 2, (True, False): 3}[(port, facing_out)]
                u = (XR - co.x) / (XR - XL) if faces_plus_y else (co.x - XL) / (XR - XL)
                zf = min(max((co.z - ZB) / (ZT - ZB), 0.002), 0.998)
                vv = (k + zf) / LIV_N
            uvl.data[li].uv = (min(max(u, 0.0005), 0.9995), min(max(vv, 0.0005), 0.9995))
