"""Nacra 17 hulls: one lofted egg-section hull per side, with the beam landings and daggerboard case fairings
blended into the deck by the section function itself (no separate mound objects, so the mesh stays closed and manifold).
Public: build_hull(mats, parent) -> Hull object; hull_section(x, side) -> (ring points, deck flags); landing_weights(x).
Reads n17_common tables + C.FRAME_Z/C.REAR_Z.

Section: z of the WAIST = SHEER(x) (widest point, ~75 % up), deck dome CROWN above it (tangent-vertical at the waist, so no
gunwale corner), rounded-V lower body from the waist down to the keel. Ring order starts at the deck centre, goes outboard,
down the topside, round the keel, up the inboard side and back over the dome.
UVs: U = (x - X_STERN)/LOA (0.025..0.975), V = normalised girth; port hull V 0..0.5, starboard 0.5..1; cap fans in the U margins.
"""
import math
import numpy as np
import bpy
import n17_common as C
from n17_common import *

NU, NL = 13, 18                       # ring points per side on the dome (centre excluded, waist included) / lower body (waist & keel excluded)
assert 2 + 2 * (NU + NL) == N_RING
BEAM_HALF_H = {"front": 0.0375, "rear": 0.030}
BOARD_DY = BOARD_Y - HULL_Y           # board case offset outboard of the hull centreline


def _fall(d, plateau, fade):
    d = abs(d)
    if d <= plateau:
        return 1.0
    if d >= plateau + fade:
        return 0.0
    t = (d - plateau) / fade
    return 1.0 - t * t * (3 - 2 * t)


def landing_weights(x):
    """(L_front, L_rear, B_board) fairing weights along x."""
    return (_fall(x - FRONT_BEAM_X, 0.095, 0.16), _fall(x - REAR_BEAM_X, 0.055, 0.14), _fall(x - BOARD_X, 0.14, 0.12))


def landing_xs():
    xs = []
    for c, r in ((FRONT_BEAM_X, 0.22), (REAR_BEAM_X, 0.20), (BOARD_X, 0.28)):
        n = int(r / 0.04)
        xs += [c + k * 0.04 for k in range(-n, n + 1)]
    return xs


def hull_section(x, side):
    zk, zw = interp(KEEL, x), interp(SHEER, x)
    wo, wi = interp(W_OUT, x), interp(W_IN, x)
    crown = crown_at(x)
    lf, lr, bw = landing_weights(x)
    # beam landings: a local saddle whose top is the beam underside (small raise only where the dome falls away below it);
    # the dome itself is untouched elsewhere, so the deck line stays fair from transom to stem.
    pads = [(L, zb - hh - 0.006) for L, zb, hh in ((lf, C.FRAME_Z, BEAM_HALF_H["front"]), (lr, C.REAR_Z, BEAM_HALF_H["rear"])) if L > 0]

    def pad(z):
        for L, zp in pads:
            z += L * max(0.0, zp - z)
        return z

    zw0 = zw
    zw = pad(zw0)                                     # waist (deck/topside junction) lifted with the pad
    depth_w = max(zw - zk, 0.004)
    tf = (x - X_STERN) / LOA
    a_out = 2.5 + (1.5 - 2.5) * tf ** 1.2            # rounder U aft, finer V forward
    a_in = 2.9 + (1.7 - 2.9) * tf ** 1.2             # inboard side a little flatter/more vertical
    b_pow = 0.52
    yc = HULL_Y * side
    pts, deck = [], []

    def top_z(y_off, w):
        tt = min(1.0, abs(y_off) / max(w, 1e-4))
        z = pad(zw0 + crown * (1 - tt * tt) ** 0.6)
        dz = 0.022 * bw * math.exp(-((y_off - BOARD_DY) / 0.07) ** 2) \
            - 0.012 * bw * math.exp(-((y_off - BOARD_DY) / 0.022) ** 2) * _fall(x - BOARD_X, 0.08, 0.08)   # case fairing + slot dent
        return z + dz

    def lower(j, w, a):
        u = 0.5 - 0.5 * math.cos(math.pi * j / (NL + 1))
        return w * (1.0 - u ** a) ** b_pow, zw - depth_w * u

    pts.append((x, yc + side * 0.0, top_z(0.0, wo))); deck.append(True)
    for k in range(1, NU + 1):                                  # outboard dome, centre -> waist
        tt = math.sin(0.5 * math.pi * k / NU)
        pts.append((x, yc + side * wo * tt, top_z(wo * tt, wo))); deck.append(tt < 0.82)
    for j in range(1, NL + 1):
        yy, zz = lower(j, wo, a_out)
        pts.append((x, yc + side * yy, zz)); deck.append(False)
    pts.append((x, yc + side * (wo - wi) * 0.25, zk)); deck.append(False)
    for j in range(NL, 0, -1):
        yy, zz = lower(j, wi, a_in)
        pts.append((x, yc - side * yy, zz)); deck.append(False)
    for k in range(NU, 0, -1):
        tt = math.sin(0.5 * math.pi * k / NU)
        pts.append((x, yc - side * wi * tt, top_z(-wi * tt, wi))); deck.append(tt < 0.82)
    assert len(pts) == N_RING
    if side < 0:
        pts = [pts[0]] + pts[:0:-1]; deck = [deck[0]] + deck[:0:-1]
    return pts, deck


def _build_side(side, voff):
    xs = station_xs(landing_xs())
    rings, flags = [], []
    for x in xs:
        p, d = hull_section(float(x), side)
        rings.append(p); flags.append(d)
    nr, n = len(rings), N_RING
    verts = [tuple(p) for r in rings for p in r]
    faces, face_uv, face_mat = [], [], []
    # per-vertex (u, v)
    uv = {}
    for i, r in enumerate(rings):
        u = 0.025 + 0.95 * (xs[i] - X_STERN) / LOA
        cum = [0.0]
        for j in range(n):
            a, b = np.array(r[j]), np.array(r[(j + 1) % n])
            cum.append(cum[-1] + float(np.linalg.norm(b - a)))
        for j in range(n + 1):
            uv[(i, j)] = (u, voff + 0.005 + 0.49 * cum[j] / cum[-1])
    for i in range(nr - 1):
        for j in range(n):
            j2 = (j + 1) % n
            a, b = i * n + j, i * n + j2
            faces.append((a, b, b + n, a + n))
            face_uv.append([uv[(i, j)], uv[(i, j + 1)], uv[(i + 1, j + 1)], uv[(i + 1, j)]])
            face_mat.append(1 if (flags[i][j] and flags[i][j2] and flags[i + 1][j] and flags[i + 1][j2]) else 0)
    # cap fans (transom, bow)
    for i, flip, u0 in ((0, True, 0.0), (nr - 1, False, 0.98)):
        r = np.array(rings[i]); c = len(verts); verts.append(tuple(r.mean(axis=0)))
        ymin, ymax, zmin, zmax = r[:, 1].min(), r[:, 1].max(), r[:, 2].min(), r[:, 2].max()
        cuv = lambda p: (u0 + 0.018 * (p[1] - ymin) / max(ymax - ymin, 1e-6), voff + 0.005 + 0.49 * (p[2] - zmin) / max(zmax - zmin, 1e-6))
        cc = (u0 + 0.009, voff + 0.25)
        for j in range(n):
            a, b = i * n + j, i * n + (j + 1) % n
            if flip:
                faces.append((c, b, a)); face_uv.append([cc, cuv(verts[b]), cuv(verts[a])])
            else:
                faces.append((c, a, b)); face_uv.append([cc, cuv(verts[a]), cuv(verts[b])])
            face_mat.append(0)
    return verts, faces, face_uv, face_mat, nr


def build_hull(mats, parent):
    all_v, all_f, all_uv, all_mi, sharp = [], [], [], [], set()
    for side, voff in ((1, 0.0), (-1, 0.5)):
        v, f, fuv, fm, nr = _build_side(side, voff)
        off = len(all_v)
        all_v += v
        all_f += [tuple(i + off for i in face) for face in f]
        all_uv += fuv; all_mi += fm
        n = N_RING
        for i in (0, nr - 1):                                    # transom / bow rims stay crisp against the flat caps
            for j in range(n):
                sharp.add(frozenset((off + i * n + j, off + i * n + (j + 1) % n)))
    me = bpy.data.meshes.new("Hull")
    me.from_pydata(all_v, [], all_f)
    me.validate()
    assert len(me.polygons) == len(all_f), "validate dropped faces"
    uvl = me.uv_layers.new(name="UVMap")
    for p, fuv in zip(me.polygons, all_uv):
        for li, uvv in zip(p.loop_indices, fuv):
            uvl.data[li].uv = uvv
    for m in (mats["livery"], mats["deck"]):
        me.materials.append(m)
    for p, mi in zip(me.polygons, all_mi):
        p.material_index = mi; p.use_smooth = True
    try:
        attr = me.attributes.new("sharp_edge", "BOOLEAN", "EDGE")
        for e in me.edges:
            attr.data[e.index].value = frozenset(e.vertices) in sharp
    except Exception as ex:
        print("sharp_edge attr failed", ex)
    ob = bpy.data.objects.new("Hull", me)
    bpy.context.scene.collection.objects.link(ob)
    if parent:
        ob.parent = parent
    return ob
