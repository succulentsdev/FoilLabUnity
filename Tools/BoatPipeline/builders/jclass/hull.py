"""Topaz (2015 Hoek/Holland Jachtbouw) hull: spoon bow, counter stern, lofted hull, long-chord keel plane (no bulb), spade rudder abutting it, teak deck slab, continuous low bulwark.

Built in the shared params frame (keel bottom at height 0, waterline at height DRAFT).
Blender axes while building: +X bow, +Y port, +Z up == params 'y_up'. The caller shifts
everything down by DRAFT at the very end so the master has Z=0 at the static waterline.
"""
import math
import numpy as np
from . import params as P

WL = P.DRAFT
DECK_T = 0.04            # teak deck slab thickness; hull top sits this far below deck_y
RAIL_W, RAIL_H = 0.22, 0.15
X_END = 21.3             # last loft station (hull tip), just short of X_BOW so the tip cap is sane

# canoe-body bottom (centreline) height vs x, traced from the Hoek J8 profile drawing (21.83 px/m, WL 4.65): spoon bow, counter stern; crosses WL at +-14.0 (LWL 28.0)
HK_TABLE = [(-21.3, 6.25), (-20.7, 6.10), (-19.9, 5.91), (-18.6, 5.64), (-17.4, 5.37), (-16.1, 5.10), (-14.8, 4.83), (-14.0, 4.65),
            (-12.6, 4.30), (-11.4, 4.02), (-10.7, 3.60), (-9.0, 3.05), (-7.0, 2.65), (-5.0, 2.35), (-2.5, 2.25), (0.0, 2.35),
            (3.0, 2.85), (6.0, 3.45), (9.0, 3.95), (11.5, 4.30), (13.0, 4.55), (14.0, 4.65), (15.7, 5.17), (17.4, 5.73),
            (19.2, 6.23), (20.6, 6.62), (21.3, 6.85)]
# Keel plane bottom edge traced from the drawing (x, height above keel bottom): rounded foot, deepest at x~-4.7, straight LE ramp (15 deg) up to the WL at x=14.0
KEEL_BOTTOM = [(-9.70, 0.86), (-9.21, 0.63), (-8.75, 0.45), (-8.29, 0.36), (-7.83, 0.27), (-6.92, 0.135), (-6.0, 0.045), (-5.08, 0.0),
               (-4.17, 0.0), (-3.25, 0.09), (-2.34, 0.23), (-1.42, 0.45), (-0.5, 0.68), (0.41, 0.95), (1.33, 1.17), (3.62, 1.81),
               (8.2, 3.07), (12.78, 4.33), (14.0, 4.65)]
KEEL_TE = -9.7                                # fin trailing edge (vertical); rudder LE sits on it
KEEL_T = 0.36                                 # max half thickness (t/c capped: chord 11-24 m so 9% would be absurd)
KEEL_TOP = 4.72
RUDDER_TE = [(0.0, -9.40), (1.31, -9.99), (1.85, -10.17), (2.39, -10.35), (2.93, -10.49), (3.48, -10.67), (4.1, -10.85)]   # (height, TE x) traced


def _pchip(table):
    xs = np.array([t[0] for t in table], float)
    ys = np.array([t[1] for t in table], float)
    h = np.diff(xs)
    d = np.diff(ys) / h
    m = np.zeros_like(ys)
    for k in range(1, len(xs) - 1):
        if d[k - 1] * d[k] > 0:
            w1 = 2 * h[k] + h[k - 1]
            w2 = h[k] + 2 * h[k - 1]
            m[k] = (w1 + w2) / (w1 / d[k - 1] + w2 / d[k])
    m[0], m[-1] = d[0], d[-1]

    def f(x):
        x = float(np.clip(x, xs[0], xs[-1]))
        k = int(np.clip(np.searchsorted(xs, x, side="right") - 1, 0, len(xs) - 2))
        t = (x - xs[k]) / h[k]
        return float((2 * t**3 - 3 * t**2 + 1) * ys[k] + (t**3 - 2 * t**2 + t) * h[k] * m[k]
                     + (-2 * t**3 + 3 * t**2) * ys[k + 1] + (t**3 - t**2) * h[k] * m[k + 1])
    return f


hk = _pchip(HK_TABLE)


def _smooth(t):
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def hull_hd(x):
    return P.deck_y(x) - DECK_T


def section_shape(x):
    """Return (p, q) superellipse exponents of the section at x. S(u) = (1-(1-u)^p)^(1/q)."""
    phi = min(max(P.deck_half_beam(x) / (P.BEAM / 2), 0.0), 1.0)
    if x < 0:   # stern: rounder, fuller counter
        q = 1.25 + 0.95 * phi ** 1.1
        p = 1.05 + 0.50 * phi ** 1.2
    else:       # bow: finer, more V
        q = 1.10 + 1.0 * phi ** 1.2
        p = 1.0 + 0.5 * phi ** 1.4
    return p, q


def S(u, p, q):
    u = min(max(u, 0.0), 1.0)
    return (1.0 - (1.0 - u) ** p) ** (1.0 / q)


def station_xs(n=96):
    s = np.linspace(0.0, 1.0, n)
    # clustered toward both tips, still dense in the middle
    t = 0.5 - 0.5 * np.cos(np.pi * s)
    t = 0.65 * t + 0.35 * s
    return -X_END + 2 * X_END * t


def row_us(R, x, h0, h1):
    return np.array([(j / R) ** 1.45 for j in range(R + 1)])


def hull_rings(R=34, K=8, nst=96):
    xs = station_xs(nst)
    rings = []
    for x in xs:
        h0, h1 = hk(x), hull_hd(x)
        hb = max(P.deck_half_beam(x), 0.012)
        p, q = section_shape(x)
        us = row_us(R, x, h0, h1)
        pts = []
        for j in range(R, -1, -1):                       # port, deck edge down to keel
            u = us[j]
            pts.append((x, hb * S(u, p, q), h0 + (h1 - h0) * u))
        for j in range(1, R + 1):                        # starboard, keel up to deck edge
            u = us[j]
            pts.append((x, -hb * S(u, p, q), h0 + (h1 - h0) * u))
        for k in range(1, K):                            # across the (hidden) deck top, stbd -> port
            pts.append((x, -hb + 2 * hb * k / K, h1))
        rings.append(pts)
    return rings


def _mat(bpy, name, rgb, rough=0.35, metal=0.0, spec=0.5):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*rgb, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    for k in ("Specular IOR Level", "Specular"):
        if k in b.inputs:
            b.inputs[k].default_value = spec
            break
    m.diffuse_color = (*rgb, 1.0)
    return m


def materials(bpy):
    return {
        "antifoul": _mat(bpy, "Mat_Hull_Antifoul", (0.025, 0.36, 0.31), 0.38, spec=0.3),
        "boot": _mat(bpy, "Mat_Hull_BootTop", (0.86, 0.87, 0.88), 0.25),
        "navy": _mat(bpy, "Mat_Hull_Navy", (0.006, 0.008, 0.024), 0.22, spec=0.35),
        "teak": _mat(bpy, "Mat_Deck_Teak", (0.42, 0.27, 0.13), 0.62),
        "gold": _mat(bpy, "Mat_Rail_Gold", (0.80, 0.58, 0.20), 0.28, 0.6),
        "varnish": _mat(bpy, "Mat_Rail_Varnish", (0.30, 0.13, 0.05), 0.30),
    }


def _loft_obj(cad, name, rings, mats, mat_fn, collection, cap_start="ngon", cap_end="ngon", uv_fn=None):
    v, f, _, _ = cad.loft_rings(rings, close_ring=True, cap_start=cap_start, cap_end=cap_end)
    uvs = [uv_fn(p) for p in v] if uv_fn else None
    mi = []
    for face in f:
        c = np.mean([v[i] for i in face], axis=0)
        mi.append(mat_fn(c))
    return cad.new_mesh_obj(name, v, f, uvs=uvs, mats=mats, mat_idx=mi, collection=collection)


def build_hull(bpy, cad, mats, col):
    import bmesh
    rings = hull_rings()
    ob = _loft_obj(cad, "Hull", rings, [mats["antifoul"], mats["boot"], mats["navy"]], lambda c: 2, col,
                   uv_fn=lambda p: (p[0] / 40.0 + 0.5, p[2] / 8.0))
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    for hz in (WL - 0.05, WL + 0.17):
        geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(0, 0, hz), plane_no=(0, 0, 1), clear_inner=False, clear_outer=False)
    for f in bm.faces:
        h = sum(v.co.z for v in f.verts) / len(f.verts)
        f.material_index = 0 if h < WL - 0.05 else (1 if h < WL + 0.17 else 2)
        f.smooth = True
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()
    return ob


def deck_slab(bpy, cad, mats, col, n=60, K=10):
    """Flush teak deck: top face exactly on params.deck_y(x), deck_half_beam(x)."""
    xs = station_xs(n)
    rings = []
    for x in xs:
        hb = max(P.deck_half_beam(x) - 0.005, 0.01)
        ht = P.deck_y(x)
        hb_ = ht - DECK_T
        top = [(x, -hb + 2 * hb * k / K, ht) for k in range(K + 1)]            # stbd -> port along top
        bot = [(x, hb - 2 * hb * k / K, hb_ + 0.001) for k in range(K + 1)]    # port -> stbd along bottom
        rings.append(top + bot)

    def uvf(p):
        return (p[0] * 0.5, p[1] * 0.5)
    v, f, _, _ = cad.loft_rings(rings, close_ring=True, cap_start="ngon", cap_end="ngon")
    mi = [0] * len(f)
    try:
        from .deck import make_teak_deck_material
        plank = make_teak_deck_material(bpy)
        return cad.new_mesh_obj("Deck_Teak", v, f, uvs=[uvf(p) for p in v], mats=[plank], mat_idx=mi, collection=col)
    except Exception as e:
        print("@@hull: plank material unavailable:", e, flush=True)
    return cad.new_mesh_obj("Deck_Teak", v, f, uvs=[uvf(p) for p in v], mats=[mats["teak"]], mat_idx=mi, collection=col)


def _closed_loop(cad, name, profile, mat, col, step=0.4):
    """Closed ring-loft around the whole deck outline (port stern -> stbd side -> bow -> port -> transom).
    profile: list of (inward offset d, dz) in the section; outer face at deck edge. Welded closed."""
    import bmesh
    xs = np.arange(-P.X_BOW + 0.65, P.X_BOW - 0.45, step)
    xs = np.unique(np.concatenate([xs, [-P.X_BOW + 0.65, P.X_BOW - 0.45]]))
    hb = lambda x: P.deck_half_beam(x) - 0.003
    path = [(x, -hb(x)) for x in xs]                                  # starboard, stern -> bow
    xb = xs[-1]
    path += [(xb, -hb(xb) * (1 - k / 3.0) + hb(xb) * (k / 3.0)) for k in range(1, 3)]   # across the stem
    path += [(x, hb(x)) for x in xs[::-1]]                            # port, bow -> stern
    xa = xs[0]
    path += [(xa, hb(xa) * (1 - k / 5.0) - hb(xa) * (k / 5.0)) for k in range(1, 5)]    # across the transom
    pts = np.array(path)
    n = len(pts)
    rings = []
    for i in range(n):
        a = pts[(i + 1) % n] - pts[(i - 1) % n]
        tl = math.hypot(a[0], a[1])
        tx, ty = a[0] / tl, a[1] / tl
        nx, ny = -ty, tx                                              # left of travel == inward (CCW loop)
        x, y = pts[i]
        z0 = P.deck_y(x) - 0.02 if abs(y) > 0 else P.deck_y(x)
        rings.append([(x + nx * d, y + ny * d, z0 + dz) for d, dz in profile])
    rings.append(rings[0])
    v, f, _, _ = cad.loft_rings(rings, close_ring=True, cap_start=False, cap_end=False)
    bm = bmesh.new()
    for p in v:
        bm.verts.new(p)
    bm.verts.ensure_lookup_table()
    for face in f:
        try:
            bm.faces.new([bm.verts[i] for i in face])
        except ValueError:
            pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy_mesh_from_bm(bm)
    bm.free()
    return me


def bpy_mesh_from_bm(bm):
    return ([tuple(v.co) for v in bm.verts], [tuple(v.index for v in f.verts) for f in bm.faces])


def bulwark(bpy, cad, mats, col):
    """Continuous low bulwark (navy outer face, 0.42 m) with a 0.22 m varnished-teak cap rail."""
    out = []
    for nm, prof, mk in (("Bulwark", [(0.0, 0.0), (0.075, 0.0), (0.075, 0.40), (0.0, 0.40)], "navy"),
                         ("Bulwark_Cap", [(-0.02, 0.40), (0.20, 0.40), (0.20, 0.455), (-0.02, 0.455)], "varnish")):
        v, f = _closed_loop(cad, nm, prof, mats[mk], col)
        ob = cad.new_mesh_obj(nm, v, f, uvs=[(p[0] / 40.0 + 0.5, p[2] / 8.0) for p in v], mats=[mats[mk]], mat_idx=[0] * len(f), collection=col)
        out.append(ob)
    return out


def _airfoil(n=22, tc=0.12):
    """Closed-TE symmetric section, unit chord, LE at x=0. Returns list of (xc, half_thickness)."""
    xc = 0.5 - 0.5 * np.cos(np.linspace(0, np.pi, n))
    th = 5 * tc * (0.2969 * np.sqrt(xc) - 0.1260 * xc - 0.3516 * xc**2 + 0.2843 * xc**3 - 0.1036 * xc**4)
    return xc, th


def _foil_ring(le, chord, y_off, tc, hgt, tscale=1.0, n=22, flare=None):
    """flare(x, half_t) -> half_t scaled (root fillet)."""
    xc, th = _airfoil(n, tc)
    fl = flare or (lambda x, t: t)
    up = [(le - c * chord, y_off + fl(le - c * chord, t * chord * tscale), hgt) for c, t in zip(xc, th)]
    lo = [(le - c * chord, y_off - fl(le - c * chord, t * chord * tscale), hgt) for c, t in zip(xc[-2:0:-1], th[-2:0:-1])]
    return up + lo


def _interp(tab, x):
    xs = [t[0] for t in tab]
    ys = [t[1] for t in tab]
    return float(np.interp(x, xs, ys))


def kb(x):
    """Keel bottom height vs x (centreline), from the traced drawing."""
    return _interp(KEEL_BOTTOM, x)


def _slice_ends(h):
    """(x_aft, x_fwd) of the fin at height h."""
    xs = np.linspace(KEEL_TE, 14.0, 4000)
    b = np.interp(xs, [t[0] for t in KEEL_BOTTOM], [t[1] for t in KEEL_BOTTOM])
    inside = np.where(b <= h)[0]
    if len(inside) == 0:
        return None
    return float(xs[inside[0]]), float(xs[inside[-1]])


def _naca_norm(c):
    f = lambda c: 0.2969 * np.sqrt(c) - 0.1260 * c - 0.3516 * c**2 + 0.2843 * c**3 - 0.1015 * c**4
    return f(c) / f(0.3)


def keel(bpy, cad, mats, col):
    """Long-chord Topaz keel plane: horizontal NACA-00xx-style slices (LE forward, blunt TE at x=-9.7), plan outline from the traced drawing
    (rounded foot, 15 deg straight LE ramp), thickness capped at 0.72 m, smooth root fillet into the hull."""
    hs = [0.0, 0.012, 0.03, 0.06, 0.10, 0.16, 0.24, 0.34] + list(np.arange(0.46, KEEL_TOP - 0.05, 0.13)) + [KEEL_TOP]
    rings = []
    n = 26
    cs = 0.5 - 0.5 * np.cos(np.linspace(0, np.pi, n))
    for h in hs:
        ends = _slice_ends(max(h, 1e-4))
        if ends is None:
            continue
        xa, xf = ends
        if h == 0.0:
            xa, xf = -5.08, -4.17
        ch = xf - xa
        if h > KEEL_TOP - 0.02:
            xf = min(xf, 13.9)
            ch = xf - xa
        edge = min(1.0, math.sqrt(max(h, 0.0) / 0.34)) if h < 0.34 else 1.0    # rounded foot
        up, lo = [], []
        for c in cs:
            x = xf - c * ch
            half = KEEL_T * float(_naca_norm(c)) * min(1.0, 0.09 * ch / (2 * KEEL_T)) + 0.04 * c * (1.0 if ch > 0.6 else 0.3)
            half *= edge
            dh = hk(x) - h                                     # distance below the hull bottom
            if dh < 0.8:                                       # root fillet
                half *= 1.0 + 1.1 * _smooth(1.0 - dh / 0.8)
            up.append((x, half + 0.003, h))
            lo.append((x, -(half + 0.003), h))
        rings.append(up + lo[-2:0:-1])
    v, f, _, _ = cad.loft_rings(rings, close_ring=True, cap_start="ngon", cap_end="ngon")
    return cad.new_mesh_obj("Keel_Fin", v, f, uvs=[(p[0] / 24.0 + 0.5, p[2] / 5.0) for p in v],
                            mats=[mats["antifoul"]], mat_idx=[0] * len(f), collection=col)


def stem_cap(bpy, cad, mats, col):
    """Small gold cap plate on the stem head."""
    xc = P.X_BOW - 0.55
    zc = P.deck_y(xc) + 0.30
    rings = []
    nx, m = 10, 14
    for i in range(nx + 1):
        s = i / nx
        k = max((1 - (2 * s - 1) ** 2) ** 0.5, 0.05)
        x = xc + 0.30 - 0.60 * s
        rings.append([(x, 0.13 * k * math.cos(2 * math.pi * j / m), zc + 0.10 * k * math.sin(2 * math.pi * j / m)) for j in range(m)])
    v, f, _, _ = cad.loft_rings(rings, close_ring=True, cap_start="ngon", cap_end="ngon")
    return cad.new_mesh_obj("Stem_Cap", v, f, uvs=[(p[0], p[2]) for p in v], mats=[mats["gold"]], mat_idx=[0] * len(f), collection=col)


def rudder(bpy, cad, mats, col):
    """Raked spade rudder forming the keel's trailing flap (LE on the fin TE, TE per the traced drawing); returns (obj, stock_x, top_h)."""
    stock_x = -10.0
    h_top, h_bot = hk(stock_x) + 0.55, 1.15
    le = KEEL_TE + 0.03
    rings = []
    m = 12
    for i in range(m + 1):
        h = h_bot + (h_top - h_bot) * i / m
        te = _interp(RUDDER_TE, h)
        ch = max(le - te, 0.25)
        rings.append(_foil_ring(le, ch, 0.0, 0.12, h, tscale=1.0))
    rings.insert(0, _foil_ring(le, 0.25, 0.0, 0.12, h_bot - 0.02, tscale=0.25))
    v, f, _, _ = cad.loft_rings(rings, close_ring=True, cap_start="ngon", cap_end="ngon")
    ob = cad.new_mesh_obj("Rudder", v, f, uvs=[(p[0] / 12.0 + 0.5, p[2] / 4.0) for p in v],
                          mats=[mats["antifoul"]], mat_idx=[0] * len(f), collection=col)
    return ob, stock_x, h_top


def cove_line(bpy, cad, mats, col):
    """Thin gold cove stripe (real mesh ribbon, 0.07 m tall, proud 8 mm) along both topsides 0.33 m below the cap-rail top, following the sheer, tapering at both ends."""
    out = []
    x0, x1 = -18.1, 17.4
    xs = np.linspace(x0, x1, 130)
    W = 0.035
    for side, nm in ((1.0, "Cove_Port"), (-1.0, "Cove_Stbd")):
        rings = []
        for x in xs:
            t = (x - x0) / (x1 - x0)
            k = min(1.0, t / 0.06, (1 - t) / 0.10) ** 0.7
            k = max(k, 0.04)
            hb = P.deck_half_beam(x) + 0.001
            zc = P.deck_y(x) + 0.455 - 0.33
            rows = [(0.0, -W), (0.007, -W * 0.5), (0.010, 0.0), (0.007, W * 0.5), (0.0, W)]
            rings.append([(x, side * (hb + dy * k), zc + dz * k) for dy, dz in rows])
        v, f, _, _ = cad.loft_rings(rings, close_ring=True, cap_start="ngon", cap_end="ngon")
        out.append(cad.new_mesh_obj(nm, v, f, uvs=[(p[0] / 40.0 + 0.5, p[2] / 8.0) for p in v],
                                    mats=[mats["gold"]], mat_idx=[0] * len(f), collection=col))
    return out


def build(bpy, cad, P_):
    """Build all hull-owned geometry into EXPORT_HULL. Returns dict of objects."""
    export = cad.ensure_collection("EXPORT_HULL")
    mats = materials(bpy)
    out = {}
    out["hull"] = build_hull(bpy, cad, mats, export)
    out["deck"] = deck_slab(bpy, cad, mats, export)
    out["bulwark"] = bulwark(bpy, cad, mats, export)
    out["keel"] = keel(bpy, cad, mats, export)
    out["cove"] = cove_line(bpy, cad, mats, export)
    out["stem_cap"] = stem_cap(bpy, cad, mats, export)
    rud, sx, ht = rudder(bpy, cad, mats, export)
    out["rudder"] = rud
    out["rudder_stock"] = (sx, ht)
    return out
