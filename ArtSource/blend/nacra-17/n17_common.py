"""Nacra 17 shared dimensions, tables, interpolation and mesh helpers (ported from build_nacra-17.py v6, geometry unchanged).

1 unit = 1 m, +X bow, -X stern, +Y port, Z = 0 static waterline.
Other modules: `import n17_common as C`, call `C.init_derived()` once (build_master does), then read C.FRAME_Z, C.REAR_Z,
C.STEP_Z, C.SPRIT_TIP as module attributes (never `from n17_common import FRAME_Z`: that binds before init).
Owner: dimensions/tables and generic mesh helpers only; no scene objects are created here except via new_obj().
"""
import math
import bpy
import numpy as np

# ---------------------------------------------------------------- principal dimensions
LOA = 5.25                              # keel tip (bow) to transom
X_STERN, X_BOW = -LOA / 2, LOA / 2
BEAM_OA = 2.59
HALF_W_OUT = 0.245                      # outboard half-breadth at the waist (widest point): hull 0.48 m wide
HULL_Y = BEAM_OA / 2 - HALF_W_OUT       # 1.05 hull centreline; outboard edge at 1.295
X_STEM_TOP = 2.50                       # stem head (deck still ~0.36 m up); the keel tip at X_BOW is the forward-most point
N_RING = 64

# Keel z(x): shallow rocker (bottom ~0.12 below the waterline amidships), forefoot lifting to the keel tip.
KEEL = [(-2.625, 0.040), (-2.60, 0.026), (-2.45, 0.000), (-2.2, -0.034), (-1.8, -0.067), (-1.0, -0.103), (-0.2, -0.118),
        (0.4, -0.116), (1.1, -0.100), (1.8, -0.068), (2.2, -0.040), (2.45, -0.022), (2.55, -0.004), (2.60, 0.022), (2.625, 0.060)]
# SHEER z(x) = height of the WAIST (widest point of the egg section, ~75 % of the way up). The deck dome rises CROWN above it.
# Stem: near-plumb (tip ring is a ~0.2 m tall sliver), deck rolling down into the stem head, small radius at the head and forefoot.
SHEER = [(-2.625, 0.290), (-2.60, 0.297), (-2.55, 0.299), (-2.2, 0.298), (-1.6, 0.302), (-0.5, 0.305), (0.5, 0.308), (1.5, 0.308),
         (2.1, 0.302), (2.35, 0.296), (2.50, 0.288), (2.57, 0.278), (2.60, 0.270), (2.615, 0.260), (2.625, 0.245)]
CROWN = [(-2.625, 0.085), (-1.5, 0.125), (0.5, 0.130), (1.8, 0.125), (2.3, 0.105), (2.5, 0.070), (2.6, 0.035), (2.625, 0.018)]
# Half-breadths at the waist (outboard, inboard). Full to ~1.2 m from the bow, then closing to a pointed, slightly rounded nose;
# the transom is wide with tight plan corners (crisp edge between topsides and the flat transom).
W_OUT = [(-2.625, 0.218), (-2.60, 0.234), (-2.55, 0.241), (-2.40, 0.245), (-1.8, 0.245), (-0.6, 0.245), (0.4, 0.241),
         (1.0, 0.238), (1.6, 0.226), (2.0, 0.200), (2.25, 0.156), (2.42, 0.106), (2.52, 0.066), (2.58, 0.036), (2.61, 0.016), (2.625, 0.005)]
W_IN = [(-2.625, 0.208), (-2.60, 0.224), (-2.55, 0.230), (-2.40, 0.233), (-1.8, 0.233), (-0.6, 0.233), (0.4, 0.229),
        (1.0, 0.226), (1.6, 0.214), (2.0, 0.190), (2.25, 0.148), (2.42, 0.101), (2.52, 0.063), (2.58, 0.034), (2.61, 0.015), (2.625, 0.005)]

FRONT_BEAM_X = 0.03                     # 2.6 m aft of the bow tip (line drawing)
REAR_BEAM_X = -2.00
BOARD_X = -0.62                         # daggerboard case, between the beams (line drawing side view)
BOARD_Y = 2.264 / 2                     # lower bearings 2.264 apart
SPRIT_PITCH = math.radians(2.5)
MAST_LEN = 9.1
MAST_RAKE = math.radians(4.0)

# FRAME_Z, REAR_Z, STEP_Z, SPRIT_TIP are created by init_derived() (reading them earlier raises AttributeError on purpose).

def interp(table, x):
    xs, ys = zip(*table)
    xs, ys = np.array(xs), np.array(ys)
    h = np.diff(xs); d = np.diff(ys) / h
    m = np.zeros_like(ys)
    for k in range(1, len(xs) - 1):
        if d[k - 1] * d[k] > 0:
            w1, w2 = 2 * h[k] + h[k - 1], h[k] + 2 * h[k - 1]
            m[k] = (w1 + w2) / (w1 / d[k - 1] + w2 / d[k])
    m[0], m[-1] = d[0], d[-1]
    k = int(np.clip(np.searchsorted(xs, x) - 1, 0, len(xs) - 2))
    t = (x - xs[k]) / h[k]
    h00, h10, h01, h11 = 2*t**3 - 3*t**2 + 1, t**3 - 2*t**2 + t, -2*t**3 + 3*t**2, t**3 - t**2
    return float(h00*ys[k] + h10*h[k]*m[k] + h01*ys[k+1] + h11*h[k]*m[k+1])


def new_obj(name, verts, faces, uvs=None, mats=None, mat_idx=None, smooth=True, parent=None):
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
    for p in me.polygons:
        p.use_smooth = smooth
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if parent:
        ob.parent = parent
    return ob


def new_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.15):
    """Pivot empty (plain axes). Local transform loc/rot (Euler XYZ radians) relative to parent."""
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.empty_display_type = "PLAIN_AXES"; e.empty_display_size = size
    e.location = loc; e.rotation_euler = rot
    if parent:
        e.parent = parent
    return e


def loft(rings, close_ring=True, cap_start=True, cap_end=True, u_vals=None):
    nr, n = len(rings), len(rings[0])
    verts, uvs, faces, fv = [], [], [], []
    for i, r in enumerate(rings):
        u = u_vals[i] if u_vals is not None else i / (nr - 1)
        for j, p in enumerate(r):
            verts.append(tuple(p)); uvs.append((u, j / n))
    seg = n if close_ring else n - 1
    for i in range(nr - 1):
        for j in range(seg):
            a, b = i * n + j, i * n + (j + 1) % n
            faces.append((a, b, b + n, a + n)); fv.append(j)
    for cap, i, flip in ((cap_start, 0, True), (cap_end, nr - 1, False)):
        if cap:
            c = len(verts)
            ring = np.array(rings[i]); verts.append(tuple(ring.mean(axis=0)))
            uvs.append((0.0 if i == 0 else 1.0, 0.5))
            for j in range(n):
                a, b = i * n + j, i * n + (j + 1) % n
                faces.append((c, b, a) if flip else (c, a, b)); fv.append(-1)
    return verts, faces, uvs, fv


def merge(parts):
    v, f, uv = [], [], []
    for pv, pf, puv, *_ in parts:
        off = len(v); v += pv; uv += puv; f += [tuple(i + off for i in face) for face in pf]
    return v, f, uv


def rounded_rect(w, h, r=None, n=24, e=2 / 6.0):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        pts.append((w / 2 * math.copysign(abs(c) ** e, c), h / 2 * math.copysign(abs(s) ** e, s)))
    return pts


def beam_along(p0, p1, section, stations=4, taper=None):
    p0, p1 = np.array(p0, float), np.array(p1, float)
    d = p1 - p0; L = np.linalg.norm(d); d /= L
    up = np.array([0, 0, 1.0])
    if abs(np.dot(up, d)) > 0.9:
        up = np.array([1.0, 0, 0])
    side = np.cross(up, d); side /= np.linalg.norm(side)
    up = np.cross(d, side)
    rings = []
    for t in np.linspace(0, 1, stations):
        c = p0 + d * L * t
        s = taper(t) if taper else 1.0
        rings.append([tuple(c + side * a * s + up * b * s) for a, b in section])
    return loft(rings)


def foil_section(chord, thick, n=28):
    """NACA 00tt, rounded leading edge at x = 0, sharp trailing edge at x = chord. Callers negate x (and y) so the nose faces +X."""
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        xc = 0.5 * (1 + math.cos(a))
        yt = 5 * thick * (0.2969 * math.sqrt(xc) - 0.126 * xc - 0.3516 * xc**2 + 0.2843 * xc**3 - 0.1036 * xc**4)
        pts.append((xc * chord, math.copysign(yt * chord, math.sin(a))))
    return pts


def crown_at(x):
    wo, wi = interp(W_OUT, x), interp(W_IN, x)
    return interp(CROWN, x) * min(1.0, ((wo + wi) / 0.46) ** 0.5)


def station_xs(extra=()):
    """~64 base stations (cosine/linear blend), clustered at transom and bow, plus caller-supplied local clusters."""
    t = np.linspace(0, 1, 50)
    s = 0.55 * (0.5 - 0.5 * np.cos(np.pi * t)) + 0.45 * t
    xs = list(X_STERN + LOA * s)
    xs += [X_STERN + d for d in (0.006, 0.014, 0.025, 0.04, 0.06)]
    xs += [X_BOW - d for d in (0.003, 0.008, 0.015, 0.025, 0.04, 0.06, 0.09)]
    xs += list(extra)
    xs = sorted(x for x in xs if X_STERN - 1e-9 <= x <= X_BOW + 1e-9)
    out = [xs[0]]
    for x in xs[1:]:
        if x - out[-1] > 0.0025:
            out.append(x)
    out[0], out[-1] = X_STERN, X_BOW
    return np.array(out)


def deck_z(x, y_off=0.0):
    """Deck height at station x, y_off from the hull centreline (+ = outboard). Beam-landing / board-case fairings are NOT included."""
    wo, wi = interp(W_OUT, x), interp(W_IN, x)
    w = wo if y_off >= 0 else wi
    tt = max(-1.0, min(1.0, y_off / max(w, 1e-3)))
    return interp(SHEER, x) + crown_at(x) * (1 - tt * tt) ** 0.6


def init_derived():
    """Compute the deck-derived heights/points once; call before any build_* module reads them."""
    global FRAME_Z, REAR_Z, STEP_Z, SPRIT_TIP
    FRAME_Z = deck_z(FRONT_BEAM_X) - 0.020               # beams sink into the dome centre; small local landings carry them at the hull edges
    REAR_Z = deck_z(REAR_BEAM_X) - 0.020
    STEP_Z = FRAME_Z + 0.065
    sx = X_BOW + 0.76
    SPRIT_TIP = (sx, 0.0, FRAME_Z + (sx - FRONT_BEAM_X) * math.tan(SPRIT_PITCH))
