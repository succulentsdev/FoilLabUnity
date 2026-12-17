"""18ft skiff hull v2: lofted from a lines table (hull_v2_lines.json), written from scratch (does not use edit_hull.py).

blender -b <master copy>.blend -P build_hull_v2.py -- <out.blend> [--lines <hull_v2_lines.json>] [--npz <mesh.npz>]

Idempotent: deletes the object `Hull`, lofts a new one in its place (same Mat_* materials, same collection), saves <out.blend>.
Never run it with <out.blend> = the tracked master unless the integrator means to.

Shape (all data in the JSON):
- Planar stations at constant x, clustered at the stem and transom (spacing law in "mesh").
- Each half-section: keel point K -> bottom panel -> knuckle C -> topside panel -> deck edge G -> crowned deck -> centreline.
  Bottom and topside are quadratic curves (straight when deadrise/flare are null); keel, knuckle and deck edge are rounded
  with rational quadratic (exact circular) fillets of the tabled radii, so the knuckle stays a radius, never a facet.
- Every section has the same girth point count per segment, so each girth row is a smooth longitudinal line.
- Half-breadths are interpolated as hb^2 (monotone cubic), ending with slope 2r at the stem: each line meets the stem in a
  round of radius r instead of a wedge. keel_z forward of the forefoot junction is a circular forefoot arc that turns vertical
  at the stem; the stem then gets a small rake by shearing x with height near the bow.
- The last station has zero breadth: port and starboard merge on the stem line, the transom is a flat cap.
"""
import json
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np


# ---------------------------------------------------------------- monotone cubic (PCHIP, Fritsch-Carlson; Blender has no scipy)
def pchip_slopes(x, y):
    h = np.diff(x)
    dl = np.diff(y) / h
    d = np.zeros_like(y)
    for k in range(1, len(y) - 1):
        if dl[k - 1] * dl[k] > 0:
            w1, w2 = 2 * h[k] + h[k - 1], h[k] + 2 * h[k - 1]
            d[k] = (w1 + w2) / (w1 / dl[k - 1] + w2 / dl[k])
    for k, (h0, h1, d0, d1) in ((0, (h[0], h[1], dl[0], dl[1])), (-1, (h[-1], h[-2], dl[-1], dl[-2]))):
        e = ((2 * h0 + h1) * d0 - h0 * d1) / (h0 + h1)
        if np.sign(e) != np.sign(d0):
            e = 0.0
        elif np.sign(d0) != np.sign(d1) and abs(e) > abs(3 * d0):
            e = 3 * d0
        d[k] = e
    return d


class Hermite:
    def __init__(self, x, y, d=None):
        self.x, self.y = np.asarray(x, float), np.asarray(y, float)
        self.d = pchip_slopes(self.x, self.y) if d is None else np.asarray(d, float)

    def __call__(self, xq, der=0):
        xq = np.asarray(xq, float)
        i = np.clip(np.searchsorted(self.x, xq) - 1, 0, len(self.x) - 2)
        h = self.x[i + 1] - self.x[i]
        t = (xq - self.x[i]) / h
        y0, y1, d0, d1 = self.y[i], self.y[i + 1], self.d[i] * h, self.d[i + 1] * h
        if der == 0:
            return ((2 * t**3 - 3 * t**2 + 1) * y0 + (t**3 - 2 * t**2 + t) * d0 + (-2 * t**3 + 3 * t**2) * y1 + (t**3 - t**2) * d1)
        return ((6 * t**2 - 6 * t) * y0 + (3 * t**2 - 4 * t + 1) * d0 + (-6 * t**2 + 6 * t) * y1 + (3 * t**2 - 2 * t) * d1) / h

HERE = Path(__file__).resolve().parent
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else None
LINES = Path(argv[argv.index("--lines") + 1]) if "--lines" in argv else HERE / "hull_v2_lines.json"
NPZ = argv[argv.index("--npz") + 1] if "--npz" in argv else None

L = json.loads(LINES.read_text(encoding="utf-8"))
cols = L["columns"]
rows = L["stations"]
T = {c: np.array([np.nan if r[i] is None else float(r[i]) for r in rows]) for i, c in enumerate(cols)}
XS = T["x"]
STEM = L["stem"]
X_TIP = float(STEM["x_tip"])
X_AFT = float(L["transom_x"])
MESH = L["mesh"]


# ---------------------------------------------------------------- longitudinal interpolation
def pchip(col):
    return Hermite(XS, T[col])


def hb_interp(col, tip_r):
    """Monotone cubic on hb^2 with the stem-end slope set to -2r, so hb ~ sqrt(2 r dx) at the stem (a round)."""
    q = T[col] ** 2
    d = pchip_slopes(XS, q)
    d[-1] = -2.0 * tip_r
    # keep the last interval monotone (Fritsch-Carlson limit)
    h = XS[-1] - XS[-2]
    delta = (q[-1] - q[-2]) / h
    if delta != 0:
        a, b = d[-2] / delta, d[-1] / delta
        if a * a + b * b > 9:
            t = 3 / math.hypot(a, b)
            d[-2], d[-1] = t * a * delta, t * b * delta
    f = Hermite(XS, q, d)
    return lambda x: np.sqrt(np.clip(f(x), 0.0, None))


F_CHB = hb_interp("chine_hb", L["tip_round"]["chine_r"])
F_DHB = hb_interp("deck_hb", L["tip_round"]["deck_r"])
F = {c: pchip(c) for c in ("chine_z", "gunwale_z", "chine_r", "keel_r", "gunwale_r", "deck_crown")}
F_KEEL = pchip("keel_z")
F_KEEL_D = lambda x: F_KEEL(x, der=1)


def angle_offset(col, chord):
    """Tabled tangent angle -> offset from the station's chord angle (null = 0 = straight panel), interpolated along x,
    so an angle given at a few stations never extrapolates and fades to a straight panel where it is null."""
    off = np.array([0.0 if np.isnan(a) else c - a for a, c in zip(T[col], chord)])
    f = Hermite(XS, off)
    return lambda x: float(f(x))


_ch_dead = np.degrees(np.arctan2(T["chine_z"] - T["keel_z"], np.maximum(T["chine_hb"], 1e-6)))
_ch_flare = np.degrees(np.arctan2(T["deck_hb"] - T["chine_hb"], T["gunwale_z"] - T["chine_z"]))
F_DEADRISE_OFF = angle_offset("deadrise_deg", _ch_dead)
F_FLARE_OFF = angle_offset("flare_deg", _ch_flare)

# forefoot: circular arc tangent to the keel line at x_j, vertical at the stem
R_FF = float(STEM["forefoot_radius"])


def _ff_radius(xj):
    phi = math.atan(float(F_KEEL_D(xj)))
    return (X_TIP - xj) / max(1e-6, 1 - math.sin(phi)), phi


lo, hi = X_TIP - 1.5, X_TIP - 1e-5
for _ in range(80):
    mid = 0.5 * (lo + hi)
    if _ff_radius(mid)[0] > R_FF:
        lo = mid
    else:
        hi = mid
X_J = 0.5 * (lo + hi)
_R, PHI_J = _ff_radius(X_J)
FF_XC = X_TIP - _R
FF_ZC = float(F_KEEL(X_J)) + _R * math.cos(PHI_J)


def keel_z(x):
    if x <= X_J:
        return float(F_KEEL(x))
    dx = min(x - FF_XC, _R)
    return FF_ZC - math.sqrt(max(0.0, _R * _R - dx * dx))


# ---------------------------------------------------------------- section geometry (port half, 2D y,z)
def poly_len(P):
    return np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]


def at_len(P, s):
    c = poly_len(P)
    s = np.clip(s, 0, c[-1])
    return np.c_[np.interp(s, c, P[:, 0]), np.interp(s, c, P[:, 1])]


def unit(v, fallback):
    n = np.linalg.norm(v)
    return v / n if n > 1e-9 else np.asarray(fallback, float)


def quad(P0, P1, P2, n=240, w=1.0, s0=0.0, s1=1.0):
    s = np.linspace(s0, s1, n)[:, None]
    a, b, c = (1 - s) ** 2, 2 * w * s * (1 - s), s ** 2
    return (a * P0 + b * P1 + c * P2) / (a + b + c)


def panel(P0, P2, tan0=None, tan2=None):
    """Quadratic from P0 to P2. tan0 = unit tangent at P0 or tan2 at P2 (else straight). Control limited to +-25 deg off chord."""
    ch = P2 - P0
    Lc = np.linalg.norm(ch)
    if Lc < 1e-9:
        return np.repeat(P0[None], 240, 0)
    cu = ch / Lc
    if tan0 is None and tan2 is None:
        return quad(P0, 0.5 * (P0 + P2), P2)
    t = tan0 if tan0 is not None else tan2
    cosd = max(math.cos(math.radians(25)), float(np.dot(t, cu)))
    u = 0.5 * Lc / cosd
    P1 = P0 + t * u if tan0 is not None else P2 - t * u
    return quad(P0, P1, P2)


def smin(t, s):
    return t * s / math.sqrt(t * t + s * s) if t > 0 and s > 0 else 0.0


def corner(Pin, Pout, r, frac=0.4):
    """Fillet between polyline Pin (ending at the corner) and Pout (starting at it). Returns (Pin trimmed, arc, Pout trimmed)."""
    Cn = Pout[0]
    lin, lout = poly_len(Pin)[-1], poly_len(Pout)[-1]
    a = unit(Pin[-1] - Pin[max(0, len(Pin) - 6)], (0, 1))
    b = unit(Pout[min(len(Pout) - 1, 5)] - Pout[0], (0, 1))
    th = math.acos(max(-1.0, min(1.0, float(np.dot(a, b)))))
    t = smin(r * math.tan(th / 2), frac * min(lin, lout)) if th > 1e-4 else 0.0
    T1 = at_len(Pin, lin - t)[0]
    T2 = at_len(Pout, t)[0]
    arc = quad(T1, Cn, T2, n=120, w=math.cos(th / 2))
    cin = poly_len(Pin)
    cout = poly_len(Pout)
    Pin_t = np.vstack([Pin[cin < lin - t], T1])
    Pout_t = np.vstack([T2, Pout[cout > t]])
    return Pin_t, arc, Pout_t


def resample(P, n, include_end=False):
    c = poly_len(P)
    s = np.linspace(0, c[-1], n + 1)
    pts = at_len(P, s)
    return pts if include_end else pts[:-1]


SEGS = ("keel_arc", "bottom", "chine_arc", "topside", "gunwale_arc", "deck")


def section(x):
    """Half-section at x. The keel round sits inside the V corner, so the corner is dropped until the round's
    lowest point lands on the tabled keel_z (keel_z is the true keel line / draft datum)."""
    kz = keel_z(x)
    P, tags, info = _section(x, kz)
    P, tags, info = _section(x, kz - (P[0, 1] - kz))
    info["kz"] = float(P[0, 1])
    return P, tags, info


def _section(x, kz):
    cz, gz = float(F["chine_z"](x)), float(F["gunwale_z"](x))
    chb, dhb = float(F_CHB(x)), float(F_DHB(x))
    crown = max(0.0, float(F["deck_crown"](x)))
    cz = max(cz, kz + 1e-4)
    gz = max(gz, cz + 1e-4)
    K, C, G = np.array([0.0, kz]), np.array([chb, cz]), np.array([dhb, gz])
    dr = math.degrees(math.atan2(cz - kz, max(chb, 1e-6))) - F_DEADRISE_OFF(x)
    fl = math.degrees(math.atan2(dhb - chb, gz - cz)) - F_FLARE_OFF(x)
    t0 = np.array([math.cos(math.radians(dr)), math.sin(math.radians(dr))])
    t2 = np.array([math.sin(math.radians(fl)), math.cos(math.radians(fl))])
    bottom = panel(K, C, tan0=t0)
    topside = panel(C, G, tan2=t2)
    ys = np.linspace(dhb, 0, 120)
    deck = np.c_[ys, gz + crown * (1 - (ys / dhb) ** 2) if dhb > 1e-9 else np.full_like(ys, gz)]
    # chine and deck-edge fillets
    bottom, chine_arc, topside = corner(bottom, topside, float(F["chine_r"](x)))
    topside, gun_arc, deck = corner(topside, deck, float(F["gunwale_r"](x)))
    # keel fillet against the mirrored bottom (symmetric, keep the port half)
    a = unit(bottom[min(len(bottom) - 1, 5)] - bottom[0], (0, 1))
    th = math.pi - 2 * math.atan2(a[1], a[0])          # turn angle at the keel
    lb = poly_len(bottom)[-1]
    t = smin(float(F["keel_r"](x)) * math.tan(th / 2), 0.35 * lb) if th > 1e-4 else 0.0
    T2 = at_len(bottom, t)[0]
    T1 = np.array([-T2[0], T2[1]])
    keel_arc = quad(T1, K, T2, n=121, w=math.cos(th / 2), s0=0.5, s1=1.0)
    keel_arc[0, 0] = 0.0
    bottom = np.vstack([T2, bottom[poly_len(bottom) > t]])
    parts = {"keel_arc": keel_arc, "bottom": bottom, "chine_arc": chine_arc, "topside": topside,
             "gunwale_arc": gun_arc, "deck": deck}
    pts, tags = [], []
    for k in SEGS:
        n = int(MESH[k])
        last = k == "deck"
        p = resample(parts[k], n, include_end=last)
        pts.append(p)
        tags += [k] * len(p)
    P = np.vstack(pts)
    P[:, 0] = np.maximum(P[:, 0], 0.0)
    P[-1, 0] = 0.0
    info = {"kz": kz, "cz": cz, "chb": chb, "gz": gz, "dhb": dhb,
            "deadrise_chord": math.degrees(math.atan2(cz - kz, chb)) if chb > 1e-6 else 90.0,
            "flare_chord": math.degrees(math.atan2(dhb - chb, gz - cz))}
    return P, tags, info


# ---------------------------------------------------------------- stations
def stations():
    m = MESH

    def h(x):
        hh = min(m["spacing_max"], m["spacing_bow_min"] + m["spacing_bow_growth"] * (X_TIP - x),
                 m["spacing_transom_min"] + m["spacing_transom_growth"] * (x - X_AFT))
        for x0, x1, sp in m.get("refine", []):          # extra stations where a line bends hard (deck shoulder)
            hh = min(hh, sp + 0.3 * max(0.0, x0 - x, x - x1))
        return hh
    xx = np.linspace(X_AFT, X_TIP, 20001)
    s = np.r_[0, np.cumsum(np.diff(xx) / np.array([h(0.5 * (a + b)) for a, b in zip(xx[:-1], xx[1:])]))]
    n = int(round(s[-1]))
    return np.interp(np.linspace(0, s[-1], n + 1), s, xx)


def smoothstep(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- build
def build():
    X = stations()
    secs = [section(x) for x in X]
    H = len(secs[0][0])
    tags = secs[0][1]
    gz_tip = float(F["gunwale_z"](X_TIP))
    tan_rake = math.tan(math.radians(STEM["rake_deg"]))
    rb0, rb1 = STEM["rake_blend"]
    ring = list(range(H)) + list(range(H - 2, 0, -1))      # port keel->deck centre, then starboard back
    side = [1] * H + [-1] * (H - 2)
    M = len(ring)
    deck_start = tags.index("deck")

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    V = []
    girth = []
    for x, (P, _, _) in zip(X, secs):
        b = smoothstep(rb0, rb1, x)
        g = poly_len(P[:deck_start + 1])
        g = g / g[-1] if g[-1] > 1e-9 else np.linspace(0, 1, len(g))
        girth.append(g)
        rowv = []
        for j, sgn in zip(ring, side):
            y, z = P[j]
            xx = x - (gz_tip - z) * tan_rake * b
            rowv.append(bm.verts.new((xx, sgn * y, z)))
        V.append(rowv)
    bm.verts.ensure_lookup_table()

    def vcoord(i, k):
        j, sgn = ring[k], side[k]
        u = (X[i] - X_AFT) / (X_TIP - X_AFT)
        if j >= deck_start:
            yv = sgn * secs[i][0][j][0]
            return u, 0.825 - 0.35 * yv / 1.72
        gg = girth[i][j]
        return u, (0.325 * (1 - gg) if sgn > 0 else 0.325 + 0.325 * gg)

    for i in range(len(X) - 1):
        for k in range(M):
            k2 = (k + 1) % M
            f = bm.faces.new((V[i][k], V[i + 1][k], V[i + 1][k2], V[i][k2]))
            deck = ring[k] >= deck_start and ring[k2] >= deck_start
            f.material_index = 1 if deck else 0
            f.smooth = True
            for loop, (ii, kk) in zip(f.loops, ((i, k), (i + 1, k), (i + 1, k2), (i, k2))):
                if deck:
                    j, sgn = ring[kk], side[kk]
                    loop[uv].uv = ((X[ii] - X_AFT) / (X_TIP - X_AFT), 0.825 - 0.35 * sgn * secs[ii][0][j][0] / 1.72)
                else:
                    u_, v_ = vcoord(ii, kk)
                    if ring[kk] >= deck_start:      # deck-edge vertex on a side face: side mapping at the edge
                        v_ = 0.0 if side[kk] > 0 else 0.65
                    loop[uv].uv = (u_, v_)
    tf = bm.faces.new(V[0])
    tf.material_index = 0
    tf.smooth = False
    for loop in tf.loops:
        co = loop.vert.co
        loop[uv].uv = (0.004 + 0.004 * co.y, 0.3 + 0.3 * co.z)

    # bow: the zero-breadth last station collapses port onto starboard along the stem line
    bmesh.ops.remove_doubles(bm, verts=V[-1], dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges[:], dist=1e-7)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.normal_update()
    vol = bm.calc_volume(signed=True)
    if vol < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
        vol = -vol
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if not f.smooth])   # transom cap
    for e in bm.edges:
        e.smooth = not (len(e.link_faces) == 2 and (e.link_faces[0].smooth != e.link_faces[1].smooth))
    return bm, X, secs, vol


def main():
    old = bpy.data.objects.get("Hull")
    mats, colls = [], []
    if old is not None:
        mats = [s.material for s in old.material_slots]
        colls = list(old.users_collection)
        me_old = old.data
        bpy.data.objects.remove(old, do_unlink=True)
        if me_old.users == 0:
            bpy.data.meshes.remove(me_old)
    if not colls:
        colls = [bpy.data.collections.get("Hull") or bpy.context.scene.collection]
    if not mats:
        mats = [bpy.data.materials.get("Mat_Hull_Paint"), bpy.data.materials.get("Mat_Deck_NonSkid")]

    bm, X, secs, vol = build()
    me = bpy.data.meshes.new("Hull")
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new("Hull", me)
    for c in colls:
        c.objects.link(ob)
    me.update()

    co = np.array([v.co[:] for v in me.vertices])
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    print("@@HULLV2 stations", len(X), "girth", len(secs[0][0]), "tris", tris, "volume_m3", round(vol, 3))
    print("@@HULLV2 bbox x %.3f..%.3f  y %.3f..%.3f  z %.3f..%.3f" % (co[:, 0].min(), co[:, 0].max(), co[:, 1].min(),
                                                                         co[:, 1].max(), co[:, 2].min(), co[:, 2].max()))
    print("@@HULLV2 forefoot junction x=%.3f slope=%.1fdeg stem foot z=%.3f R=%.3f" % (X_J, math.degrees(PHI_J), FF_ZC, _R))
    for xq in (-2.7, -2.0, -1.0, 0.0, 0.8, 1.4, 1.8, 2.1, 2.3, 2.5, 2.6, 2.7):
        _, _, inf = section(xq)
        print("@@HULLV2 x=%5.2f keel %.3f chine %.3f/%.3f gunwale %.3f/%.3f deadrise %.1f flare %.1f" % (
            xq, inf["kz"], inf["cz"], inf["chb"], inf["gz"], inf["dhb"], inf["deadrise_chord"], inf["flare_chord"]))
    if NPZ:
        f = np.array([p.vertices[:] for p in me.polygons if len(p.vertices) == 3] +
                     [[p.vertices[0], p.vertices[i], p.vertices[i + 1]] for p in me.polygons if len(p.vertices) > 3
                      for i in range(1, len(p.vertices) - 1)])
        # port-side girth rows (keel, knuckle = middle of the chine round, deck edge = middle of the gunwale round), sheared
        tags = secs[0][1]
        jk = (tags.index("chine_arc") + len(tags) - tags[::-1].index("chine_arc")) // 2
        jg = (tags.index("gunwale_arc") + len(tags) - tags[::-1].index("gunwale_arc")) // 2
        gz_tip = float(F["gunwale_z"](X_TIP))
        rows = {}
        for name, j in (("keel_row", 0), ("knuckle_row", jk), ("edge_row", jg)):
            pts = []
            for x, (P, _, _) in zip(X, secs):
                y, z = P[j]
                b = smoothstep(*STEM["rake_blend"], x)
                pts.append((x - (gz_tip - z) * math.tan(math.radians(STEM["rake_deg"])) * b, y, z))
            rows[name] = np.array(pts)
        np.savez(NPZ, v=co, f=f, **rows)
    if OUT:
        Path(OUT).parent.mkdir(parents=True, exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=str(Path(OUT).resolve()), copy=False)
        print("@@HULLV2 saved", OUT)


main()
