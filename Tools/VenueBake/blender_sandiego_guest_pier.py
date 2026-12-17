# blender_sandiego_guest_pier.py: the walkable San Diego guest pier (PlayerMarina) and its dock cleat, built procedurally in Blender.
# Run: D:/Blender/blender.exe -b --factory-startup -P Tools/VenueBake/blender_sandiego_guest_pier.py -- <glb_dir> [blend_dir] [preview_dir]
#   e.g. -- Assets/StreamingAssets/marina Tools/VenueBake/sandiego_assets Tools/VenueBake/preview/guest_pier
# Output (loaded at runtime through glTFast, like the USS Midway; no editor import step):
#   guest_pier.glb  pier frame: x out along the walkway from the seawall (0 .. WALK_LEN), y across with the fingers on +y, z up from still water
#                   deck boards with gaps and nail lines, fascia, under-deck shadow, timber pilings with white caps and a waterline stain band,
#                   rubber fender strips on every slip-facing edge, a power pedestal at each finger root
#   dock_cleat.glb  a 30 cm galvanised horn cleat, horn along x, base on z = 0
# The plan constants below must match Assets/FoilLab/Runtime/Presentation/Marina/MarinaSite.cs (the colliders and slips are laid out there).
import bpy, sys, math, os
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cda_lib
from cda_lib import poly, box

for _o in list(bpy.data.objects): bpy.data.objects.remove(_o, do_unlink=True)   # the factory scene's cube, camera and light
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
GLB = argv[0] if argv else "sandiego_assets"
BLEND = os.path.abspath(argv[1]) if len(argv) > 1 and argv[1] else None
PREVIEW = os.path.abspath(argv[2]) if len(argv) > 2 else None

# ---- plan (MarinaSite.cs) ------------------------------------------------------------------------------------------------------------------
SLIPS, WALK_HW, FINGER_LEN, FINGER_HW, PITCH, FIRST, DECK = 3, 1.25, 11.0, 0.6, 13.0, 4.0, 0.6
WALK_LEN = FIRST + SLIPS * PITCH + 2.5
def finger_s(i): return FIRST + i * PITCH

BOARD, GAP, THICK = 0.140, 0.006, 0.035
PB = BOARD + GAP
LANES = 8                                   # boards per texture tile (each board its own tone)

# ---- surfaces and textures --------------------------------------------------------------------------------------------------------------------
cda_lib.SURF.update({
    "boards": (PB * LANES, 2.5, 0.0, "deck_v", (1, 1, 1), 0.82, 0.0),        # walkway boards: grain along y (v), one board per lane in u
    "fboards": (1.2, PB * LANES, 0.0, "deck_u", (1, 1, 1), 0.82, 0.0),       # finger boards: grain along x (u), lanes in v
    "fascia": (3.0, 0.6, 0.0, "fascia", (1, 1, 1), 0.85, 0.0),
    "piling": (1.1, 4.4, -2.6, "piling", (1, 1, 1), 0.9, 0.0),
    "cap": (1.0, 1.0, 0.0, None, (0.86, 0.86, 0.84), 0.55, 0.0),
    "rubber": (1.0, 1.0, 0.0, None, (0.035, 0.035, 0.038), 0.72, 0.0),
    "under": (1.0, 1.0, 0.0, None, (0.02, 0.018, 0.016), 0.95, 0.0),
    "pedestal": (1.0, 1.0, 0.0, None, (0.80, 0.81, 0.80), 0.4, 0.0),
    "panel": (1.0, 1.0, 0.0, None, (0.05, 0.12, 0.22), 0.35, 0.0),
    "metal": (1.0, 1.0, 0.0, None, (0.56, 0.57, 0.58), 0.42, 0.85),
})

_base_tex = cda_lib.tex_pixels
WOOD = np.array([0.50, 0.43, 0.35])          # weathered Douglas fir, a touch grey (sRGB)

def _smooth_noise(n, seed, cells):
    r = np.random.RandomState(seed); g = r.rand(cells + 1, cells + 1)
    t = np.linspace(0, cells, n, endpoint=False); i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f)
    a = g[i][:, i]; b = g[i][:, i + 1]; c = g[i + 1][:, i]; d = g[i + 1][:, i + 1]
    fx, fy = f[None, :], f[:, None]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

def _deck(n, along_v):
    """LANES boards across one axis, grain along the other: per-board tone, fine grain, a few knots, nail pairs at the joists."""
    y, x = np.mgrid[0:n, 0:n] / n
    lane_ax, grain_ax = (x, y) if along_v else (y, x)
    lane = np.minimum((lane_ax * LANES).astype(int), LANES - 1); inl = lane_ax * LANES - lane
    r = np.random.RandomState(7); tone = 0.82 + 0.3 * r.rand(LANES); hue = r.rand(LANES) * 0.06
    warp = _smooth_noise(n, 11, 6) if along_v else _smooth_noise(n, 11, 6).T
    grain = 1 + 0.07 * np.sin((inl * 22 + warp * 9 + lane * 1.7) * 2 * math.pi) * (0.6 + 0.4 * np.sin(grain_ax * 2 * math.pi * 3 + lane))
    big = 0.9 + 0.2 * (_smooth_noise(n, 13, 12) if along_v else _smooth_noise(n, 13, 12).T)
    k = tone[lane] * grain * big
    img = np.ones((n, n, 4), dtype=np.float32)
    img[..., 0] = WOOD[0] * k * (1 + hue[lane]); img[..., 1] = WOOD[1] * k; img[..., 2] = WOOD[2] * k * (1 - hue[lane])
    edge = (inl < 0.035) | (inl > 0.965); img[edge, :3] *= 0.72                       # rounded board edges read darker
    for kseed in range(5):                                                            # knots
        rr = np.random.RandomState(100 + kseed); cl, cg = rr.randint(LANES), rr.rand()
        d = np.hypot((lane_ax - (cl + 0.5) / LANES) * 3.0, (grain_ax - cg) * 1.0)
        img[d < 0.012, :3] *= 0.55; img[(d >= 0.012) & (d < 0.02), :3] *= 0.82
    for gv in (0.02, 0.5, 0.98):                                                     # nail pairs over the joists
        for off in (0.3, 0.7):
            d = np.hypot((inl - off) / LANES, grain_ax - gv)
            img[d < 0.0035, :3] = (0.12, 0.11, 0.10)
    return np.clip(img, 0, 1)

def _piling(n):
    y, x = np.mgrid[0:n, 0:n] / n            # v = (z + 2.6) / 4.4: still water at v ~ 0.59
    warp = _smooth_noise(n, 21, 5)
    grain = 1 + 0.08 * np.sin((x * 30 + warp * 6) * 2 * math.pi)
    k = (0.86 + 0.18 * _smooth_noise(n, 22, 10)) * grain
    img = np.ones((n, n, 4), dtype=np.float32)
    img[..., :3] = np.array([0.47, 0.44, 0.40])[None, None, :] * k[..., None]
    wl = 0.59
    wet = y < wl + 0.035; img[wet, :3] *= 0.45; img[wet, 1] *= 1.12                   # dark wet wood, a little green
    sub = y < wl - 0.07; img[sub, :3] = np.array([0.05, 0.07, 0.05]) * (0.8 + 0.4 * _smooth_noise(n, 23, 16))[sub][..., None]
    band = (y >= wl - 0.07) & (y < wl + 0.01)
    speck = np.random.RandomState(24).rand(n, n) > 0.55
    img[band & speck, :3] = (0.62, 0.60, 0.55)                                       # barnacles at the tide line
    stain = (y >= wl + 0.035) & (y < wl + 0.12); img[stain, :3] *= (0.75 + 0.25 * ((y[stain] - wl - 0.035) / 0.085))[:, None]
    return np.clip(img, 0, 1)

def _fascia(n):
    y, x = np.mgrid[0:n, 0:n] / n
    grain = 1 + 0.06 * np.sin((y * 14 + _smooth_noise(n, 31, 5) * 5) * 2 * math.pi)
    img = np.ones((n, n, 4), dtype=np.float32)
    img[..., :3] = (WOOD * 0.78)[None, None, :] * (grain * (0.9 + 0.2 * _smooth_noise(n, 32, 8)))[..., None]
    img[y < 0.12, :3] *= 0.7                                                           # weathering at the bottom edge
    for bx in (0.25, 0.75):                                                            # carriage bolts
        d = np.hypot(x - bx, (y - 0.5) * 0.2); img[d < 0.006, :3] = (0.35, 0.34, 0.33)
    return np.clip(img, 0, 1)

def tex(kind, n=512):
    if kind == "deck_v": return _deck(n, True)
    if kind == "deck_u": return _deck(n, False)
    if kind == "piling": return _piling(n)
    if kind == "fascia": return _fascia(n)
    return _base_tex(kind, n)
cda_lib.tex_pixels = tex

_orig_material = cda_lib.material
def material(surf):   # the deck textures are 1024 (one board is 128 px wide)
    if surf in cda_lib._mats: return cda_lib._mats[surf]
    m = _orig_material(surf)
    for nd in m.node_tree.nodes:
        if nd.type == "TEX_IMAGE" and nd.image is not None and surf in ("boards", "fboards") and nd.image.size[0] != 1024:
            im = bpy.data.images.new("gp_" + surf, 1024, 1024, alpha=False); im.pixels.foreach_set(tex(cda_lib.SURF[surf][3], 1024).ravel()); im.pack(); nd.image = im
    m.name = "guest_pier_" + surf
    return m
cda_lib.material = material

# ---- geometry -------------------------------------------------------------------------------------------------------------------------------------
def cylinder(g, cx, cy, r, z0, z1, seg=14, top=True):
    pts = [(cx + r * math.cos(2 * math.pi * i / seg), cy + r * math.sin(2 * math.pi * i / seg)) for i in range(seg)]
    for i in range(seg):
        (ax, ay), (bx, by) = pts[i], pts[(i + 1) % seg]
        poly(g, [(ax, ay, z0), (bx, by, z0), (bx, by, z1), (ax, ay, z1)], (cx, cy, (z0 + z1) / 2))
    if top: poly(g, [(x, y, z1) for x, y in pts], (cx, cy, z1 - 1))

def piling(cx, cy):
    cylinder("pier.piling", cx, cy, 0.165, -2.6, DECK + 0.95, top=False)
    cylinder("pier.cap", cx, cy, 0.172, DECK + 0.95, DECK + 1.0, top=False)            # white band
    seg = 14; apex = (cx, cy, DECK + 1.12)                                                # conical cap
    for i in range(seg):
        a0, a1 = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
        poly("pier.cap", [(cx + 0.172 * math.cos(a0), cy + 0.172 * math.sin(a0), DECK + 1.0), (cx + 0.172 * math.cos(a1), cy + 0.172 * math.sin(a1), DECK + 1.0), apex], (cx, cy, DECK + 0.9))

def fender(x0, y0, x1, y1, ox, oy):
    """A D-section rubber strip along (x0, y0)-(x1, y1) on the dock edge, bulging toward (ox, oy) (unit, outward)."""
    zt, zb, d = DECK - 0.05, DECK - 0.27, 0.07
    a = [(x0, y0, zt), (x1, y1, zt)]; b = [(x0 + ox * d, y0 + oy * d, zt - 0.04), (x1 + ox * d, y1 + oy * d, zt - 0.04)]
    c = [(x0 + ox * d, y0 + oy * d, zb + 0.04), (x1 + ox * d, y1 + oy * d, zb + 0.04)]; e = [(x0, y0, zb), (x1, y1, zb)]
    away = ((x0 + x1) / 2 - ox, (y0 + y1) / 2 - oy, (zt + zb) / 2)
    for p, q in ((a, b), (b, c), (c, e)): poly("pier.rubber", [p[0], p[1], q[1], q[0]], away)

zb = DECK - THICK
# walkway: boards across, fascia both sides and at the end, under-deck shadow, joists showing through the gaps
n = int(WALK_LEN / PB)
for i in range(n):
    x = i * PB
    box("pier.boards", x, x + BOARD, -WALK_HW, WALK_HW, zb, DECK)
box("pier.under", 0, WALK_LEN, -WALK_HW, WALK_HW, DECK - 0.33, DECK - 0.30)
for y in (-WALK_HW + 0.05, 0.0, WALK_HW - 0.05):
    box("pier.under", 0, WALK_LEN, y - 0.04, y + 0.04, DECK - 0.3, zb, top=True)
box("pier.fascia", 0, WALK_LEN, -WALK_HW - 0.05, -WALK_HW, DECK - 0.32, DECK + 0.01)   # outer side: a 1 cm lip
box("pier.fascia", 0, WALK_LEN, WALK_HW, WALK_HW + 0.05, DECK - 0.32, DECK)           # finger side: flush, the fingers butt onto it
box("pier.fascia", WALK_LEN - 0.05, WALK_LEN, -WALK_HW, WALK_HW, DECK - 0.32, DECK + 0.01)
# fingers: boards along x, fascia round the three open sides
f0 = math.ceil(WALK_HW / PB) * PB
for i in range(SLIPS + 1):
    fx = finger_s(i)
    m = int((WALK_HW + FINGER_LEN - f0) / PB)
    for j in range(m):
        y = f0 + j * PB
        box("pier.fboards", fx - FINGER_HW, fx + FINGER_HW, y, y + BOARD, zb, DECK)
    box("pier.fascia", fx - FINGER_HW, fx + FINGER_HW, WALK_HW + 0.05, f0, DECK - 0.32, DECK)   # header closing the joint
    box("pier.under", fx - FINGER_HW, fx + FINGER_HW, WALK_HW, WALK_HW + FINGER_LEN, DECK - 0.33, DECK - 0.30)
    for sx in (-1, 1):
        x = fx + sx * FINGER_HW
        box("pier.fascia", min(x, x + sx * 0.05), max(x, x + sx * 0.05), WALK_HW, WALK_HW + FINGER_LEN, DECK - 0.32, DECK + 0.01)
        fender(x + sx * 0.05, WALK_HW + 0.3, x + sx * 0.05, WALK_HW + FINGER_LEN - 0.2, sx, 0)
    box("pier.fascia", fx - FINGER_HW - 0.05, fx + FINGER_HW + 0.05, WALK_HW + FINGER_LEN, WALK_HW + FINGER_LEN + 0.05, DECK - 0.32, DECK + 0.01)
    fender(fx - FINGER_HW, WALK_HW + FINGER_LEN + 0.05, fx + FINGER_HW, WALK_HW + FINGER_LEN + 0.05, 0, 1)
    # pilings at the finger's outer end (slip side of each corner) and a power pedestal at its root
    for sx in (-1, 1): piling(fx + sx * (FINGER_HW + 0.22), WALK_HW + FINGER_LEN - 0.4)
    px, py = fx, WALK_HW - 0.45
    box("pier.pedestal", px - 0.14, px + 0.14, py - 0.11, py + 0.11, DECK, DECK + 0.95)
    box("pier.panel", px - 0.10, px + 0.10, py - 0.115, py - 0.11, DECK + 0.45, DECK + 0.8)
    box("pier.cap", px - 0.16, px + 0.16, py - 0.13, py + 0.13, DECK + 0.95, DECK + 1.0)
# walkway fenders between fingers (the bow end of every slip) and pilings down the outer side and at the end
for k in range(SLIPS):
    fender(finger_s(k) + FINGER_HW + 0.3, WALK_HW + 0.05, finger_s(k + 1) - FINGER_HW - 0.3, WALK_HW + 0.05, 0, 1)
x = 0.6
while x < WALK_LEN:
    piling(x, -WALK_HW - 0.22); x += 7.4
piling(WALK_LEN + 0.22, -WALK_HW + 0.2); piling(WALK_LEN + 0.22, WALK_HW - 0.2)

# ---- the cleat (its own .glb) ---------------------------------------------------------------------------------------------------------------
def cleat_objects():
    mat = material("metal"); parts = []
    def rounded(name, size, loc, bevel):
        bpy.ops.mesh.primitive_cube_add(size=1, location=loc); o = bpy.context.object; o.name = name; o.scale = size
        bpy.ops.object.transform_apply(scale=True)
        m = o.modifiers.new("bevel", "BEVEL"); m.width = bevel; m.segments = 3; m.limit_method = "NONE"
        bpy.ops.object.modifier_apply(modifier=m.name)
        parts.append(o); return o
    rounded("base", (0.15, 0.075, 0.016), (0, 0, 0.008), 0.006)
    for sx in (-1, 1): rounded("post", (0.036, 0.038, 0.07), (sx * 0.046, 0, 0.05), 0.009)
    horn = rounded("horn", (0.30, 0.042, 0.032), (0, 0, 0.098), 0.012)
    for v in horn.data.vertices:   # taper the horn's tips (thin, slightly raised ends)
        t = min(1.0, abs(v.co.x) / 0.15); s = 1 - 0.45 * t * t
        v.co.y *= s; v.co.z = 0.098 + (v.co.z - 0.098) * s + 0.008 * t * t
    for o in parts: o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]; bpy.ops.object.join()
    ob = bpy.context.object; ob.name = "dock_cleat"
    sm = ob.modifiers.new("sub", "SUBSURF"); sm.levels = 1; sm.render_levels = 1; bpy.ops.object.modifier_apply(modifier=sm.name)
    bpy.ops.object.shade_smooth()
    ob.data.materials.clear(); ob.data.materials.append(mat)
    ob.data.uv_layers.new(name="UVMap")
    return [ob]

# ---- build, export, preview -----------------------------------------------------------------------------------------------------------------
os.makedirs(GLB, exist_ok=True)
pier = cda_lib.build("pier")
for o in pier: o.name = "guest_pier_" + o.name.split("_", 1)[1]
cda_lib.export(pier, os.path.join(GLB, "guest_pier.glb"), os.path.join(BLEND, "guest_pier.blend") if BLEND else None)
for o in bpy.context.scene.objects: o.select_set(False)
cleat = cleat_objects()
cda_lib.export(cleat, os.path.join(GLB, "dock_cleat.glb"), os.path.join(BLEND, "dock_cleat.blend") if BLEND else None)
if PREVIEW:
    cleat[0].location = (finger_s(0) + 6.5, WALK_HW - 0.22, DECK)
    for k in range(SLIPS):
        c2 = cleat[0].copy(); c2.data = cleat[0].data; bpy.context.scene.collection.objects.link(c2); c2.location = (finger_s(k) + 6.5, WALK_HW - 0.22, DECK)
    cda_lib.preview(PREVIEW, [("pier_high", (-14, 34, 16), (22, 4, 0), 28), ("pier_low", (12, 12, 1.9), (22, 0, 0.6), 24),
                              ("cleat_close", (finger_s(0) + 7.3, WALK_HW + 0.5, DECK + 0.5), (finger_s(0) + 6.5, WALK_HW - 0.22, DECK + 0.08), 50)])
