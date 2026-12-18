"""Nacra 17 platform: carbon crossbeams (aero front beam, round rear beam with traveller), mast step ball, dolphin striker, bowsprit,
bridles, laced mesh trampoline with straps, gennaker snuffer sock, foot straps, chainplates, hatch.
Public: build_frame(mats, parent), build_trampoline(mats, parent). Everything is derived at runtime from the n17_common tables
(HULL_Y, W_IN, W_OUT, deck_z, SHEER, FRONT_BEAM_X ...) so it follows the hull when those change.
Extra objects (all in EXPORT_HULL via build_master): Frame, Traveller, Trampoline, Tramp_Lacing, Tramp_Straps, Gennaker_Sock,
Foot_Straps, Deck_Hardware.
"""
import math
import numpy as np
import n17_common as C
from n17_common import *
import n17_materials


def oval(w, h, n=28):
    return [(w / 2 * math.cos(2 * math.pi * k / n), h / 2 * math.sin(2 * math.pi * k / n)) for k in range(n)]


def end_round(t, e=0.03):
    """Taper for rounded tube ends: 1 in the middle, closing to ~0.35 over the last e of the length."""
    d = min(t, 1 - t) / e
    return 1.0 if d >= 1 else 0.35 + 0.65 * math.sqrt(max(0.0, 1 - (1 - d) ** 2))


def circle(r, n=8):
    return [(r * math.cos(2 * math.pi * k / n), r * math.sin(2 * math.pi * k / n)) for k in range(n)]


def rect(w, h):
    return [(w / 2, h / 2), (-w / 2, h / 2), (-w / 2, -h / 2), (w / 2, -h / 2)]


def sweep(path, section, radius_fn=None, caps=True, up=(0, 0, 1.0)):
    """Loft `section` (a, b) along an arbitrary polyline. side = up x tangent (horizontal), b is ~vertical. radius_fn(t) scales the section."""
    P = np.array(path, float)
    n = len(P)
    T = np.zeros_like(P)
    T[1:-1] = P[2:] - P[:-2]; T[0] = P[1] - P[0]; T[-1] = P[-1] - P[-2]
    T /= np.linalg.norm(T, axis=1)[:, None]
    rings = []
    upv = np.array(up, float)
    for i in range(n):
        t = T[i]
        u0 = upv if abs(np.dot(upv, t)) < 0.95 else np.array([1.0, 0, 0])
        s = np.cross(u0, t); s /= np.linalg.norm(s)
        u = np.cross(t, s)
        k = radius_fn(i / max(n - 1, 1)) if radius_fn else 1.0
        rings.append([tuple(P[i] + s * a * k + u * b * k) for a, b in section])
    return loft(rings, cap_start=caps, cap_end=caps)


def sphere(c, r, nr=8, n=14):
    rings = []
    for k in range(1, nr):
        th = math.pi * k / nr
        rr = r * math.sin(th)
        rings.append([(c[0] + rr * math.cos(a), c[1] + rr * math.sin(a), c[2] + r * math.cos(th))
                      for a in np.linspace(0, 2 * math.pi, n, endpoint=False)])
    return loft(rings)


def box(c, sx, sy, sz):
    x, y, z = c
    v = [(x + a * sx / 2, y + b * sy / 2, z + d * sz / 2) for d in (-1, 1) for b in (-1, 1) for a in (-1, 1)]
    f = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    return v, f, [(0, 0)] * 8


def cyl(c, r, h, n=14):
    rings = [[(c[0] + r * math.cos(a), c[1] + r * math.sin(a), c[2] + z) for a in np.linspace(0, 2 * math.pi, n, endpoint=False)]
             for z in (-h / 2, h / 2)]
    return loft(rings)


def beam_nu(bx, bz, ye, section, e=0.025):
    ts = [0, .004, .012, .025, .05, .1, .2, .35, .5]
    ts = ts + [1 - t for t in reversed(ts[:-1])]
    path = [(bx, -ye + 2 * ye * t, bz) for t in ts]
    return sweep(path, section, radius_fn=lambda f: end_round(ts[int(round(f * (len(ts) - 1)))], e))


def build_obj(name, parts, matlist, mat_of_part, parent):
    """parts = [(v, f, uv, ...)], mat_of_part = [material index per part]."""
    v, f, uv, mi = [], [], [], []
    for p, m in zip(parts, mat_of_part):
        off = len(v); v += p[0]; uv += p[2]
        f += [tuple(i + off for i in face) for face in p[1]]; mi += [m] * len(p[1])
    return new_obj(name, v, f, uv, matlist, mi, parent=parent)


# ----------------------------------------------------------------------------- shared surface definitions
def tramp_bounds():
    x0 = C.REAR_BEAM_X + 0.052
    x1 = C.FRONT_BEAM_X - 0.098
    return x0, x1


def lace_y(x):
    """|y| of the tramp lacing line on the inboard hull deck."""
    return C.HULL_Y - 0.80 * interp(W_IN, x)


def edge_z(x):
    """Height of the lacing line on the deck (the hull deck surface)."""
    return deck_z(x, -0.80 * interp(W_IN, x)) + 0.004


SAG = 0.032


def tramp_z(x, y):
    x0, x1 = tramp_bounds()
    u = (x - x0) / (x1 - x0)
    yi = lace_y(x)
    v = 0.5 + 0.5 * y / yi
    zf = C.FRAME_Z - 0.016                      # front edge slides into the beam slot
    zr = C.REAR_Z - 0.002                       # rear edge laced to the beam
    zb = edge_z(x) * 1.0
    # blend the side-edge height toward the beam edge heights at the two ends (they are all within a few mm of each other)
    z = zb + (zf - zb) * smooth_s(u, 0.9, 1.0) + (zr - zb) * smooth_s(1 - u, 0.9, 1.0)
    return z - SAG * math.sin(math.pi * min(max(u, 0), 1)) ** 0.8 * math.sin(math.pi * min(max(v, 0), 1)) ** 0.7


def smooth_s(x, e0, e1):
    t = min(max((x - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


# ----------------------------------------------------------------------------- frame
def build_frame(mats, parent):
    # livery images + hull UVs (hull already exists when build_frame runs)
    n17_materials.apply_hull_livery(mats)
    parts = []
    fb_w, fb_h = 0.17, 0.08
    rb_d = 0.085
    # front beam: flattened aero section, ends sunk into the hull landings
    ye = HULL_Y + interp(W_OUT, FRONT_BEAM_X) - 0.045
    sec = rounded_rect(fb_w, fb_h, e=0.78, n=32)
    parts.append(beam_nu(FRONT_BEAM_X, C.FRAME_Z, ye, sec))
    # rear beam: round tube
    ye = HULL_Y + interp(W_OUT, REAR_BEAM_X) - 0.04
    parts.append(beam_nu(REAR_BEAM_X, C.REAR_Z, ye, oval(rb_d, rb_d, 20)))
    # mast step: low base plate on the beam top centre with the step ball on top
    top = C.FRAME_Z + fb_h / 2
    parts.append(cyl((FRONT_BEAM_X, 0, top + 0.006), 0.062, 0.016, 20))
    parts.append(beam_along((FRONT_BEAM_X, 0, top), (FRONT_BEAM_X, 0, top + 0.03), circle(0.03, 12), 2))
    parts.append(sphere((FRONT_BEAM_X, 0, top + 0.052), 0.040, 8, 16))
    # dolphin striker: post under the front beam and rods to the beam ends
    post_bot = (FRONT_BEAM_X, 0, C.FRAME_Z - 0.26)
    parts.append(beam_along((FRONT_BEAM_X, 0, C.FRAME_Z - 0.03), post_bot, rounded_rect(0.032, 0.032), 3))
    for s in (1, -1):
        parts.append(beam_along(post_bot, (FRONT_BEAM_X, s * (HULL_Y - 0.15), C.FRAME_Z - 0.03), circle(0.0045, 6), 2))
    # lead-weight box at the striker top
    parts.append(box((FRONT_BEAM_X, 0, C.FRAME_Z - 0.065), 0.07, 0.06, 0.04))
    # bowsprit + bridles
    parts.append(beam_along((FRONT_BEAM_X + 0.05, 0, C.FRAME_Z), C.SPRIT_TIP, oval(0.07, 0.07), 8, taper=lambda t: 1.0 - 0.35 * t))
    for s in (1, -1):
        parts.append(beam_along(C.SPRIT_TIP, (X_STEM_TOP - 0.02, s * HULL_Y, deck_z(X_STEM_TOP - 0.02) + 0.01), circle(0.004, 6), 2))
    # jib sheet / cunningham blocks on the front beam top, either side of the step
    for s in (1, -1):
        parts.append(box((FRONT_BEAM_X - 0.01, s * 0.34, top + 0.012), 0.05, 0.06, 0.03))
        parts.append(box((FRONT_BEAM_X - 0.01, s * 0.62, top + 0.010), 0.04, 0.05, 0.026))
    f = build_obj("Frame", parts, [mats["hardware"]], [0] * len(parts), parent)

    # ---- mainsheet traveller on the rear beam: track + car + blocks
    zt = C.REAR_Z + rb_d / 2
    tr = []
    tr.append(box((REAR_BEAM_X, 0, zt + 0.004), 0.034, 1.20, 0.010))                       # track
    for s in (1, -1):
        tr.append(box((REAR_BEAM_X, s * 0.605, zt + 0.014), 0.04, 0.012, 0.030))           # end stops
    tr.append(box((REAR_BEAM_X, 0.0, zt + 0.030), 0.085, 0.100, 0.034))                    # car
    tr.append(cyl((REAR_BEAM_X, 0.0, zt + 0.062), 0.026, 0.030, 16))                       # ratchet block
    tr.append(box((REAR_BEAM_X + 0.0, 0.17, zt + 0.014), 0.04, 0.05, 0.026))               # chicken-line blocks
    tr.append(box((REAR_BEAM_X + 0.0, -0.17, zt + 0.014), 0.04, 0.05, 0.026))
    build_obj("Traveller", tr, [mats["hardware"]], [0] * len(tr), parent)
    return f


# ----------------------------------------------------------------------------- trampoline
def build_trampoline(mats, parent):
    x0, x1 = tramp_bounds()
    nx, ny = 28, 22
    verts, uvs, faces = [], [], []
    for i in range(nx + 1):
        x = x0 + (x1 - x0) * i / nx
        yi = lace_y(x)
        for j in range(ny + 1):
            y = -yi + 2 * yi * j / ny
            verts.append((x, y, tramp_z(x, y) + 0.002))
            uvs.append((x / 0.2, y / 0.2))
    for i in range(nx):
        for j in range(ny):
            a = i * (ny + 1) + j
            faces.append((a, a + ny + 1, a + ny + 2, a + 1))
    # lower skin so the mesh is visible/lit from below (thin fabric)
    off = len(verts)
    verts += [(x, y, z - 0.006) for x, y, z in verts[:off]]
    uvs += uvs[:off]
    faces += [tuple(reversed([k + off for k in f])) for f in faces[:nx * ny]]
    top = lambda i, j: i * (ny + 1) + j
    for i in range(nx):                                   # side walls close the pillow (one manifold island)
        for j in (0, ny):
            faces.append((top(i, j), top(i + 1, j), top(i + 1, j) + off, top(i, j) + off) if j == 0 else (top(i + 1, j), top(i, j), top(i, j) + off, top(i + 1, j) + off))
    for j in range(ny):
        for i in (0, nx):
            faces.append((top(i, j + 1), top(i, j), top(i, j) + off, top(i, j + 1) + off) if i == 0 else (top(i, j), top(i, j + 1), top(i, j + 1) + off, top(i, j) + off))
    tramp = new_obj("Trampoline", verts, faces, uvs, [mats["tramp"]], parent=parent)

    # ---- lacing: bolt-rope along both inboard hull edges, front edge and rear edge, with periodic lacing loops
    rope, loops = [], []
    for s in (1, -1):
        xs = np.linspace(x0, x1, 40)
        path = [(x, s * lace_y(x), edge_z(x) + 0.002) for x in xs]
        rope.append(sweep(path, circle(0.0075, 5)))
        for x in np.arange(x0 + 0.04, x1 - 0.03, 0.075):
            yi = lace_y(x)
            p_in = (x, s * (yi - 0.045), tramp_z(x, s * (yi - 0.045)) + 0.004)
            p_ed = (x + 0.03, s * (yi + 0.012), edge_z(x + 0.03) + 0.005)
            loops.append(sweep([p_in, ((p_in[0] + p_ed[0]) / 2, (p_in[1] + p_ed[1]) / 2, max(p_in[2], p_ed[2]) + 0.003), p_ed],
                               circle(0.0022, 4)))
    # front edge rope into the beam slot, rear edge rope laced over the rear beam
    ys_f = np.linspace(-lace_y(x1), lace_y(x1), 30)
    rope.append(sweep([(x1, y, tramp_z(x1, y) + 0.004) for y in ys_f], circle(0.008, 5)))
    ys_r = np.linspace(-lace_y(x0), lace_y(x0), 30)
    rope.append(sweep([(x0, y, tramp_z(x0, y) + 0.004) for y in ys_r], circle(0.008, 5)))
    for y in np.arange(-lace_y(x0) + 0.05, lace_y(x0) - 0.03, 0.06):
        pa = (x0 + 0.03, y, tramp_z(x0, y) + 0.006)
        pb = (C.REAR_BEAM_X, y + 0.025, C.REAR_Z + 0.047)
        pc = (C.REAR_BEAM_X - 0.046, y + 0.04, C.REAR_Z - 0.005)
        loops.append(sweep([pa, pb, pc], circle(0.0022, 4)))
    for y in np.arange(-lace_y(x1) + 0.05, lace_y(x1) - 0.03, 0.07):
        pa = (x1 - 0.03, y, tramp_z(x1, y) + 0.006)
        pb = (x1 + 0.005, y + 0.02, C.FRAME_Z - 0.02)
        loops.append(sweep([pa, pb], circle(0.0022, 4)))
    build_obj("Tramp_Lacing", rope + loops, [mats["rope"]], [0] * (len(rope) + len(loops)), parent)

    # ---- webbing: 2 short athwartships straps forward of centre, 2 full-length fore-aft straps outside the kick bar
    xc = 0.5 * (x0 + x1)
    straps = []
    wb_w, wb_t = 0.05, 0.0035

    def ribbon(pts, lift=0.005, arch=0.0):
        path = []
        n = len(pts)
        for k, (x, y) in enumerate(pts):
            a = arch * math.sin(math.pi * k / (n - 1)) if arch else 0.0
            path.append((x, y, tramp_z(x, y) + 0.003 + lift + a))
        return sweep(path, rect(wb_w, wb_t))
    xa_ = xc + 0.38
    for s in (1, -1):
        straps.append(ribbon([(xa_, s * (0.22 + 0.30 * k / 24)) for k in range(25)], 0.004, 0.014))    # 0.30 m long loops
    for s in (1, -1):
        straps.append(ribbon([(x0 + 0.03 + (x1 - x0 - 0.06) * k / 60, s * 0.50) for k in range(61)], 0.003))
    # eye plates where the athwartships straps are sewn on
    bits = []
    for s in (1, -1):
        for yy in (0.22, 0.52):
            bits.append(box((xa_, s * yy, tramp_z(xa_, s * yy) + 0.006), 0.06, 0.03, 0.006))
    build_obj("Tramp_Straps", straps + bits, [mats["webbing"]], [0] * len(straps) + [0] * len(bits), parent)

    build_sock(mats, parent)
    build_deck_hardware(mats, parent)
    return tramp


# ----------------------------------------------------------------------------- gennaker sock
def build_sock(mats, parent):
    """Snuffer sock hanging BELOW the bowsprit: mouth just forward of the front beam (tucked under its trailing edge), bag sagging
    under the sprit, running ~60 % of the way out and tied to the sprit underside at its forward end. Clearance to the sprit is
    enforced in the profile (centre line always >= bag radius + sprit radius + 8 mm below the sprit axis)."""
    tan = math.tan(SPRIT_PITCH)
    xs0 = C.FRONT_BEAM_X + 0.065
    xe = C.FRONT_BEAM_X + 0.05 + 0.60 * (C.SPRIT_TIP[0] - C.FRONT_BEAM_X - 0.05)
    L = xe - xs0
    n_s, n_a = 34, 24
    rings = []
    for i in range(n_s + 1):
        t = i / n_s
        x = xs0 + L * t
        zs = C.FRAME_Z + (x - C.FRONT_BEAM_X - 0.05) * tan            # sprit axis height at x
        sr = 0.035 * (1 - 0.35 * (x - C.FRONT_BEAM_X - 0.05) / (C.SPRIT_TIP[0] - C.FRONT_BEAM_X - 0.05))
        r = 0.095 * (1 - t) + 0.042 * t
        r *= 1.0 + 0.04 * math.sin(t * 38.0) * (0.4 + t)               # snuffer fold ripples
        clear = r * 1.06 + sr + 0.012 + 0.020 * t + 0.115 * math.sin(math.pi * t) ** 1.2   # sagging belly
        zc = zs - clear
        wob = 0.015 * math.sin(t * 9.0)
        ring = []
        for k in range(n_a):
            a = 2 * math.pi * k / n_a
            rk = r * (1.0 + 0.04 * math.cos(5 * a + t * 7.0))
            ring.append((x, wob + rk * math.cos(a) * 1.08, zc + rk * math.sin(a) * (0.94 if t < 0.8 else 1.0)))
        rings.append(ring)
    v, f, uv, _ = loft(rings, cap_start=True, cap_end=True)
    uv = [(u * L / 0.2, w * 2 * math.pi * 0.09 / 0.2 * 2) for u, w in uv]
    s_obj = new_obj("Gennaker_Sock", v, f, uv, [mats["sock"]], parent=parent)
    # mouth lip ring + short tie strap from the bag's forward end up to the sprit underside
    mouth = rings[0]
    lip = sweep([tuple(p) for p in mouth] + [tuple(mouth[0])], circle(0.006, 6), caps=True)
    zs_e = C.FRAME_Z + (xe - C.FRONT_BEAM_X - 0.05) * tan
    srr = 0.035 * (1 - 0.35 * (xe - C.FRONT_BEAM_X - 0.05) / (C.SPRIT_TIP[0] - C.FRONT_BEAM_X - 0.05))
    ztop = float(np.max([p[2] for p in rings[-1]]))
    tie = sweep([(xe, 0.0, ztop - 0.005), (xe, 0.0, zs_e - srr * 0.8)], rect(0.022, 0.004), caps=True)
    # sprit-underside lashing wrap at the tie point
    wrap = sweep([(xe, -srr * 1.05 * math.sin(a), zs_e - srr * 1.05 * math.cos(a)) for a in np.linspace(0, math.pi, 10)], circle(0.004, 5))
    build_obj("Sock_Rim", [lip, tie, wrap], [mats["webbing"]], [0, 0, 0], parent)
    return s_obj


# ----------------------------------------------------------------------------- foot straps, chainplates, hatch
def build_deck_hardware(mats, parent):
    straps, plates, rings, hatch = [], [], [], []
    # foot straps: 4 per hull = 2 aft of the rear beam, 2 between the beams; fore-aft webbing loops on the deck, outboard of centre
    xs = [C.REAR_BEAM_X - 0.22, C.REAR_BEAM_X - 0.46, C.REAR_BEAM_X + 0.62, C.REAR_BEAM_X + 0.98]
    for side in (1, -1):
        for x in xs:
            o = 0.38 * interp(W_OUT, x)                          # outboard of the hull centreline
            yy = side * (HULL_Y + o)
            L, Hh = 0.30, 0.042
            n = 22
            path = []
            for k in range(n):
                s = k / (n - 1)
                xx = x - L / 2 + L * s
                path.append((xx, yy, deck_z(xx, o) + 0.004 + Hh * math.sin(math.pi * s) ** 0.30))
            straps.append(sweep(path, rect(0.042, 0.0045)))
            for ex in (x - L / 2, x + L / 2):
                plates.append(box((ex, yy, deck_z(ex, o) + 0.003), 0.07, 0.05, 0.007))
    # shroud chainplates on the outboard deck, ~0.9 m aft of the front beam
    xc = C.FRONT_BEAM_X - 0.90
    for side in (1, -1):
        o = 0.62 * interp(W_OUT, xc)
        yy = side * (HULL_Y + o)
        z0 = deck_z(xc, o)
        plates.append(box((xc, yy, z0 + 0.004), 0.085, 0.042, 0.008))
        plates.append(box((xc, yy, z0 + 0.030), 0.012, 0.030, 0.050))
        path = [(xc, yy + 0.026 * math.sin(a) * 1.0, z0 + 0.066 + 0.026 * math.cos(a)) for a in np.linspace(0, 2 * math.pi * 0.95, 14)]
        rings.append(sweep(path, circle(0.0045, 5)))
    # round inspection hatch near the transom (centre of each hull deck)
    for side in (1, -1):
        xh = C.X_STERN + 0.42
        z0 = deck_z(xh, 0.0)
        hatch.append(cyl((xh, side * HULL_Y, z0 + 0.003), 0.095, 0.008, 24))
        hatch.append(cyl((xh, side * HULL_Y, z0 + 0.007), 0.066, 0.006, 24))
    build_obj("Foot_Straps", straps, [mats["webbing"]], [0] * len(straps), parent)
    build_obj("Inspection_Hatches", hatch, [mats["hatch"]], [0] * len(hatch), parent)
    build_obj("Deck_Hardware", plates + rings, [mats["hardware"]], [0] * (len(plates) + len(rings)), parent)
