"""Parametric building generator for the cda-west build: footprint polygon -> walls, windows, roof, porch, chimney (runs inside Blender)."""
import math, random
from kit import *

HOUSE_WALLS = [("siding_cream", 3), ("siding_white", 3), ("siding_sage", 2), ("siding_slate", 2), ("siding_yellow", 1), ("siding_tan", 2), ("siding_brown", 2),
               ("siding_grey", 2), ("siding_blue", 1), ("siding_olive", 1), ("brick_red", 1), ("brick_brown", 1), ("stucco_cream", 1.5), ("stucco_tan", 1.5)]
HOUSE_ROOFS = [("shingle_grey", 4), ("shingle_charcoal", 3), ("shingle_brown", 3), ("shingle_weathered", 2), ("metal_green", 1), ("metal_grey", 1), ("metal_red", 1),
               ("shingle_green", 1), ("shingle_red", 0.4), ("metal_brown", 0.6), ("metal_blue", 0.3)]


def pick(rng, table):
    tot = sum(w for _, w in table); r = rng.random() * tot
    for k, w in table:
        r -= w
        if r <= 0: return k
    return table[0][0]


def tex_for(name):
    """texture file stem -> (material, tile metres)."""
    if name.startswith("siding"): return mat_tex(name, name, 0.8), 1.0
    if name.startswith("brick"): return mat_tex(name, name, 0.9), 1.0
    if name.startswith("stucco"): return mat_tex(name, name, 0.95), 2.0
    if name.startswith("shingle"): return mat_tex(name, name, 0.9), 2.0
    if name == "metal_sheetpile": return mat_tex(name, name, 0.8, 0.25), 2.0   # rusty piling
    if name.startswith("metal"): return mat_tex(name, name, 0.45, 0.35), 2.0
    if name.startswith("concrete"): return mat_tex(name, name, 0.9), 2.0
    if name.startswith("gravel"): return mat_tex(name, name, 0.95), 3.0
    if name.startswith("deck"): return mat_tex(name, name, 0.85), 1.0
    raise KeyError(name)


def windows(acc, poly, zf, floors, fh, style, rng, doormid=None):
    if style == "none": return
    G = glass(); F = trim() if style in ("house",) else trim_dark()
    n = len(poly)
    for i in range(n):
        A, B = poly[i], poly[(i + 1) % n]
        dx, dy = B[0] - A[0], B[1] - A[1]; Ln = math.hypot(dx, dy)
        if Ln < 2.4: continue
        d = (dx / Ln, dy / Ln); nv = (d[1], -d[0])
        if style == "house":
            cnt = max(1, int((Ln - 1.0) / 3.0)); ww, wh, sill = 1.0, 1.35, 0.95
            pos = [(k + 0.5) * Ln / cnt for k in range(cnt)]
        elif style == "ribbon":
            cnt = max(1, int((Ln - 1.0) / 3.4)); ww, wh, sill = 2.5, max(1.3, fh - 1.9), 0.9
            pos = [(k + 0.5) * Ln / cnt for k in range(cnt)]
        else:  # curtain
            pos = [Ln / 2]; ww = max(Ln - 1.6, 1.0); wh = max(fh - 1.5, 1.4); sill = 0.75
        for f in range(floors):
            z0 = zf + f * fh + sill
            for t in pos:
                if f == 0 and doormid is not None and doormid[0] == i and abs(t - doormid[1]) < 1.2: continue
                a = (A[0] + d[0] * (t - ww / 2), A[1] + d[1] * (t - ww / 2)); b = (A[0] + d[0] * (t + ww / 2), A[1] + d[1] * (t + ww / 2))
                fa = (A[0] + d[0] * (t - ww / 2 - 0.09), A[1] + d[1] * (t - ww / 2 - 0.09)); fb = (A[0] + d[0] * (t + ww / 2 + 0.09), A[1] + d[1] * (t + ww / 2 + 0.09))
                e = 0.015
                acc.quad((fa[0] + nv[0] * e, fa[1] + nv[1] * e, z0 - 0.09), (fb[0] + nv[0] * e, fb[1] + nv[1] * e, z0 - 0.09), (fb[0] + nv[0] * e, fb[1] + nv[1] * e, z0 + wh + 0.09), (fa[0] + nv[0] * e, fa[1] + nv[1] * e, z0 + wh + 0.09), F)
                e = 0.03
                acc.quad((a[0] + nv[0] * e, a[1] + nv[1] * e, z0), (b[0] + nv[0] * e, b[1] + nv[1] * e, z0), (b[0] + nv[0] * e, b[1] + nv[1] * e, z0 + wh), (a[0] + nv[0] * e, a[1] + nv[1] * e, z0 + wh), G)


def door_on(acc, poly, zf, mat=None):
    """A front door on the longest edge; returns (edge index, position)."""
    n = len(poly); best = max(range(n), key=lambda i: math.hypot(poly[(i + 1) % n][0] - poly[i][0], poly[(i + 1) % n][1] - poly[i][1]))
    A, B = poly[best], poly[(best + 1) % n]; Ln = math.hypot(B[0] - A[0], B[1] - A[1])
    if Ln < 3: return None
    d = ((B[0] - A[0]) / Ln, (B[1] - A[1]) / Ln); nv = (d[1], -d[0]); t = Ln * 0.5
    a = (A[0] + d[0] * (t - 0.5), A[1] + d[1] * (t - 0.5)); b = (A[0] + d[0] * (t + 0.5), A[1] + d[1] * (t + 0.5)); e = 0.03
    acc.quad((a[0] + nv[0] * e, a[1] + nv[1] * e, zf), (b[0] + nv[0] * e, b[1] + nv[1] * e, zf), (b[0] + nv[0] * e, b[1] + nv[1] * e, zf + 2.1), (a[0] + nv[0] * e, a[1] + nv[1] * e, zf + 2.1), mat or door())
    return best, t


def walls(acc, poly, zb, zf, ztop, wall, base_mat, wall_tile, found=0.35):
    n = len(poly); u0 = 0.0
    for i in range(n):
        A, B = poly[i], poly[(i + 1) % n]
        acc.wallquad(A, B, zb, zf + found, base_mat[0], base_mat[1], u0)
        acc.wallquad(A, B, zf + found, ztop, wall[0], wall_tile, u0, vo=zf)
        u0 += math.hypot(B[0] - A[0], B[1] - A[1])


def roof_pitched(acc, poly, zeave, kind, pitch, over, roof, gable_wall, rng, chimney=True):
    cx, cy, ux, uy, L, W = obb(poly); vx, vy = -uy, ux
    rm, rt = roof
    rise = math.tan(math.radians(pitch)) * (W / 2 + over)
    zr = zeave + rise
    if kind == "hip":
        off = offset(poly, over); hl = max(L / 2 - W / 2 * 0.95, 0.05); end_tri = False
    else:
        off = []
        for p in poly:
            s = (p[0] - cx) * vx + (p[1] - cy) * vy
            sg = 1 if s > 0 else -1
            off.append((p[0] + vx * over * sg, p[1] + vy * over * sg))
        hl = 1e9
    def P(q):
        t = (q[0] - cx) * ux + (q[1] - cy) * uy
        if kind == "hip": t = max(-hl, min(hl, t))
        else: t = max(-L / 2, min(L / 2, t))
        return (cx + ux * t, cy + uy * t)
    n = len(off)
    for i in range(n):
        A, B = off[i], off[(i + 1) % n]
        pa, pb = P(A), P(B)
        za = zeave - (0.12 if kind == "hip" else 0.1)
        a3 = (A[0], A[1], za); b3 = (B[0], B[1], za); pa3 = (pa[0], pa[1], zr); pb3 = (pb[0], pb[1], zr)
        sl = math.hypot(pa[0] - A[0], pa[1] - A[1])
        slope = math.hypot(sl, zr - za)
        along = math.hypot(B[0] - A[0], B[1] - A[1])
        same = math.hypot(pa[0] - pb[0], pa[1] - pb[1]) < 0.05
        if kind != "hip" and same:  # gable end: vertical triangle in the wall plane
            acc.tri((poly[i][0], poly[i][1], zeave), (poly[(i + 1) % n][0], poly[(i + 1) % n][1], zeave), (pa[0], pa[1], zr), gable_wall[0], [(0, 0), (along / gable_wall[1], 0), (along / 2 / gable_wall[1], rise / gable_wall[1])])
        elif same:
            acc.tri(a3, b3, pa3, rm, [(0, 0), (along / rt, 0), (along / 2 / rt, slope / rt)])
        else:
            acc.quad(a3, b3, pb3, pa3, rm, [(0, 0), (along / rt, 0), (along / rt * 0.6, slope / rt), (along / rt * 0.4, slope / rt)])
    # ridge cap
    if chimney and rng.random() < 0.55 and L > 6:
        t = rng.choice((-1, 1)) * L * 0.18
        acc.box(cx + ux * t, cy + uy * t, 0.75, 0.75, zr - 1.2, zr + 0.9, 0, brickred(), trim_dark(), 1.0)
    return zr


def roof_flat(acc, poly, ztop, gravel, wall, extra, rng, mech=True):
    acc.poly_flat(poly, ztop - 0.45, gravel[0], gravel[1])
    # parapet cap: thin lip strip just inside the edge, reads as a pale concrete line against the sky
    n = len(poly)
    for i in range(n):
        A, B = poly[i], poly[(i + 1) % n]
        dx, dy = B[0] - A[0], B[1] - A[1]; l = math.hypot(dx, dy) or 1; nv = (dy / l, -dx / l)
        o = 0.10; A2 = (A[0] + nv[0] * o, A[1] + nv[1] * o); B2 = (B[0] + nv[0] * o, B[1] + nv[1] * o)
        acc.quad((A2[0], A2[1], ztop), (B2[0], B2[1], ztop), (B[0] - nv[0] * 0.25, B[1] - nv[1] * 0.25, ztop), (A[0] - nv[0] * 0.25, A[1] - nv[1] * 0.25, ztop), extra)
    if mech:
        cx, cy, ux, uy, L, W = obb(poly)
        for k in range(rng.randint(1, 3) if L * W > 300 else 0):
            px = cx + ux * rng.uniform(-L * 0.3, L * 0.3); py = cy + uy * rng.uniform(-L * 0.3, L * 0.3)
            acc.box(px, py, rng.uniform(1.8, 4), rng.uniform(1.5, 3), ztop - 0.45, ztop + rng.uniform(0.8, 1.6), math.atan2(uy, ux), mat_flat("hvac", (150, 152, 150), 0.6, 0.3), None)


def roof_barrel(acc, poly, zeave, roofmat, rise, gable_wall):
    cx, cy, ux, uy, L, W = obb(poly); vx, vy = -uy, ux
    N = 8
    def pt(t, s):
        h = rise * (1 - (2 * s / W) ** 2)
        return (cx + ux * t + vx * s, cy + uy * t + vy * s, zeave + h)
    for k in range(N):
        s0 = -W / 2 + W * k / N; s1 = -W / 2 + W * (k + 1) / N
        acc.quad(pt(-L / 2, s0), pt(L / 2, s0), pt(L / 2, s1), pt(-L / 2, s1), roofmat[0], [(0, 0), (L / roofmat[1], 0), (L / roofmat[1], 1.2), (0, 1.2)])
    for t in (-L / 2, L / 2):
        pts = [pt(t, -W / 2 + W * k / N) for k in range(N + 1)]
        acc.face(pts if t < 0 else pts[::-1], [(p[0] * 0.1, p[2] * 0.1) for p in pts], gable_wall[0])


def porch(acc, poly, zf, rng, roof, wallh):
    n = len(poly); best = max(range(n), key=lambda i: math.hypot(poly[(i + 1) % n][0] - poly[i][0], poly[(i + 1) % n][1] - poly[i][1]))
    A, B = poly[best], poly[(best + 1) % n]; Ln = math.hypot(B[0] - A[0], B[1] - A[1])
    if Ln < 6: return
    d = ((B[0] - A[0]) / Ln, (B[1] - A[1]) / Ln); nv = (d[1], -d[0])
    w = min(Ln * 0.55, 7.0); dep = 2.3; t0 = Ln / 2 - w / 2
    p0 = (A[0] + d[0] * t0, A[1] + d[1] * t0); p1 = (A[0] + d[0] * (t0 + w), A[1] + d[1] * (t0 + w))
    q0 = (p0[0] + nv[0] * dep, p0[1] + nv[1] * dep); q1 = (p1[0] + nv[0] * dep, p1[1] + nv[1] * dep)
    dk = tex_for("deck_weathered")
    cxy = ((p0[0] + q1[0]) / 2, (p0[1] + q1[1]) / 2); ang = math.atan2(d[1], d[0])
    acc.box(cxy[0], cxy[1], w, dep, zf - 0.1, zf + 0.35, ang, dk[0], dk[0], 1.0)
    zt = zf + 2.7
    for q in (q0, q1): acc.box(q[0] - nv[0] * 0.15, q[1] - nv[1] * 0.15, 0.14, 0.14, zf + 0.35, zt, 0, trim(), trim(), 1.0)
    rm, rt = roof
    acc.quad((p0[0], p0[1], zf + 3.0), (p1[0], p1[1], zf + 3.0), (q1[0] + nv[0] * 0.3, q1[1] + nv[1] * 0.3, zt - 0.1), (q0[0] + nv[0] * 0.3, q0[1] + nv[1] * 0.3, zt - 0.1), rm, [(0, 0), (w / rt, 0), (w / rt, 1.3), (0, 1.3)])


def dormers(acc, poly, zeave, zr, pitch, over, wall, roof, rng):
    cx, cy, ux, uy, L, W = obb(poly); vx, vy = -uy, ux
    tp = math.tan(math.radians(pitch)); half = W / 2 + over; zeb = zeave - 0.1
    if W < 6.5 or L < 7: return
    cnt = 1 if L < 11 else 2
    for k in range(cnt):
        t = (-L * 0.22 + k * L * 0.44) if cnt == 2 else rng.uniform(-L * 0.1, L * 0.1)
        for sg in (1, -1):
            if rng.random() < 0.35 and sg == -1: continue
            sf = half * 0.5; zb_ = zr - (zr - zeb) * sf / half
            hw = 1.45; w = 1.5; zp = zb_ + hw + 0.55
            s_bl = sf - hw / tp; s_r = sf - (hw + 0.55) / tp
            def P(tt, ss, zz): return (cx + ux * (t + tt) + vx * sg * ss, cy + uy * (t + tt) + vy * sg * ss, zz)
            fl, fr = P(-w / 2, sf, zb_ + hw), P(w / 2, sf, zb_ + hw)
            fb_l, fb_r = P(-w / 2, sf, zb_), P(w / 2, sf, zb_)
            peak = P(0, sf, zp); back = P(0, s_r, zp); bl, br = P(-w / 2, s_bl, zb_ + hw), P(w / 2, s_bl, zb_ + hw)
            flip = (sg == 1)
            def qd(a, b, c, d, m, uv=None):
                (acc.quad(a, b, c, d, m, uv) if flip else acc.quad(d, c, b, a, m, uv[::-1] if uv else None))
            def tr(a, b, c, m):
                (acc.tri(a, b, c, m) if flip else acc.tri(c, b, a, m))
            # front wall (wall material), glass pane, cheeks, roof planes
            qd(fb_r, fb_l, fl, fr, wall[0], [(0, 0), (w / wall[1], 0), (w / wall[1], hw / wall[1]), (0, hw / wall[1])])
            tr(fl, fr, peak, wall[0])
            e = 0.02; nx, ny = vx * sg, vy * sg
            g_ = [(p[0] + nx * e, p[1] + ny * e, p[2]) for p in (fb_r, fb_l, fl, fr)]
            ins = lambda p, dz, dt: (p[0] + ux * dt, p[1] + uy * dt, p[2] + dz)
            qd(ins(g_[0], 0.35, -0.25), ins(g_[1], 0.35, 0.25), ins(g_[2], -0.25, 0.25), ins(g_[3], -0.25, -0.25), glass())
            rm, rt = roof
            qd(fl, peak, back, bl, rm, [(0, 0), (1, 0), (1, 1.5), (0, 1.5)])
            qd(peak, fr, br, back, rm, [(0, 0), (1, 0), (1, 1.5), (0, 1.5)])
            tr(fb_l, bl, fl, wall[0]) if False else None


def house(acc, poly, g0, g1, rng, tags=None, area=None):
    tags = tags or {}
    area = area or abs(area2(poly))
    zf = g1 + 0.2; zb = min(g0, g1) - 0.4
    wet = g1 < 0.6
    if wet: zf = 0.8
    wallname = pick(rng, HOUSE_WALLS); roofname = pick(rng, HOUSE_ROOFS)
    if tags.get("_roof"): roofname = tags["_roof"]   # surveyed from the ortho
    wall = tex_for(wallname); roof = tex_for(roofname); found = tex_for("concrete_light")
    small = area < 48
    lv = tags.get("building:levels")
    floors = int(float(lv)) if lv and lv.replace('.', '').isdigit() else (1 if (small or area < 95) else (2 if rng.random() < 0.8 else 1))
    fh = 2.8
    if tags.get("_eave") is not None and not lv: floors = 1 if small else min(max(int(round((tags["_eave"] - 0.55) / fh)), 1), 3)   # lidar eave height
    zeave = zf + floors * fh + 0.35
    walls(acc, poly, zb, zf, zeave, wall, found, wall[1])
    if not small:
        dm = door_on(acc, poly, zf)
        windows(acc, poly, zf, floors, fh, "house", rng, dm)
    else:
        door_on(acc, poly, zf)
    cx, cy, ux, uy, L, W = obb(poly)
    rect = abs(area2(poly)) / max(L * W, 1)
    kind = "hip" if (rng.random() < 0.22 or rect < 0.62 or W > 12.5) else "gable"
    pitch = rng.uniform(24, 36) if not small else rng.uniform(14, 22)
    if W > 13: pitch = 18
    top = roof_pitched(acc, poly, zeave, kind, pitch, 0.45, roof, wall, rng, chimney=not small)
    if kind == "gable" and not small and pitch > 27 and floors >= 1 and rng.random() < 0.6: dormers(acc, poly, zeave, top, pitch, 0.45, wall, roof, rng)
    if wet:
        for p in poly[::max(1, len(poly) // 6)]: acc.cyl(p[0], p[1], 0.18, -3.0, zf, pile(), 6)
    if not small and rng.random() < 0.45: porch(acc, poly, zf, rng, roof, zeave - zf)
    return top


# ---- campus / civic -----------------------------------------------------------------------------------------------------------
def civic(acc, poly, g0, g1, spec, rng):
    zf = g1 + 0.25; zb = min(g0, g1) - 0.5
    floors = spec.get("floors", 2); fh = spec.get("fh", 4.0)
    wall = tex_for(spec.get("wall", "stucco_cream")); base = tex_for(spec.get("base", "concrete_warm")) if "base" in spec else tex_for("concrete_warm")
    roof = tex_for(spec.get("roof_mat", "gravel_grey"))
    zeave = zf + floors * fh + spec.get("extra", 0.0)
    # optional contrasting ground-floor brick band
    if spec.get("band"):
        band = tex_for(spec["band"]); n = len(poly); u0 = 0
        for i in range(n):
            A, B = poly[i], poly[(i + 1) % n]
            acc.wallquad(A, B, zb, zf + 0.35, base[0], base[1], u0)
            acc.wallquad(A, B, zf + 0.35, zf + fh * spec.get("bandh", 0.55), band[0], band[1], u0, vo=zf)
            acc.wallquad(A, B, zf + fh * spec.get("bandh", 0.55), zeave + (0.5 if spec["roof"] == "flat" else 0), wall[0], wall[1], u0, vo=zf)
            u0 += math.hypot(B[0] - A[0], B[1] - A[1])
    else:
        walls(acc, poly, zb, zf, zeave + (0.5 if spec["roof"] == "flat" else 0), wall, base, wall[1])
    win = spec.get("win", "ribbon")
    dm = door_on(acc, poly, zf, trim_dark())
    windows(acc, poly, zf, floors, fh, win, rng, dm)
    kind = spec["roof"]
    if kind == "flat":
        roof_flat(acc, poly, zeave + 0.5, roof, wall, tex_for("concrete_light")[0], rng)
        return zeave + 1.5
    if kind == "barrel":
        roof_barrel(acc, poly, zeave, tex_for(spec.get("roof_mat", "metal_grey")), spec.get("rise", 3.5), wall)
        return zeave + spec.get("rise", 3.5)
    return roof_pitched(acc, poly, zeave, kind, spec.get("pitch", 22), 0.7, tex_for(spec.get("roof_mat", "shingle_charcoal")), wall, rng, chimney=spec.get("chimney", False))


CAMPUS = {
    "Edminster Student Union Buidling": dict(floors=3, fh=4.1, wall="stucco_cream", band="brick_red", bandh=0.9, roof="flat", win="ribbon"),
    "Lee-Kildow Hall": dict(floors=2, fh=4.4, wall="brick_red", roof="hip", roof_mat="shingle_charcoal", pitch=14, win="ribbon"),
    "Boswell Hall": dict(floors=2, fh=5.2, wall="stucco_tan", band="brick_brown", bandh=0.7, roof="flat", win="ribbon"),
    "McClain Hall": dict(floors=2, fh=4.0, wall="brick_brown", roof="hip", roof_mat="shingle_brown", pitch=16, win="ribbon"),
    "Hedlund Building": dict(floors=2, fh=4.0, wall="siding_brown", roof="hip", roof_mat="metal_brown", pitch=14, win="ribbon"),
    "Siebert Building": dict(floors=2, fh=4.0, wall="stucco_tan", band="brick_brown", bandh=0.6, roof="hip", roof_mat="metal_grey", pitch=12, win="ribbon"),
    "Seiter Hall": dict(floors=3, fh=3.9, wall="brick_red", roof="flat", win="ribbon"),
    "Sherman Building": dict(floors=1, fh=4.4, wall="stucco_cream", roof="hip", roof_mat="shingle_charcoal", pitch=22, win="ribbon"),
    "Christianson Gymnasium": dict(floors=2, fh=5.4, wall="stucco_tan", roof="barrel", roof_mat="metal_grey", rise=4.0, win="ribbon"),
    "Molstead Library": dict(floors=3, fh=4.3, wall="concrete_warm", band="brick_red", bandh=0.6, roof="flat", win="curtain"),
    "NIC Residence Hall": dict(floors=4, fh=3.2, wall="brick_brown", roof="hip", roof_mat="shingle_brown", pitch=20, win="house"),
    "Meyer Health and Sciences Building": dict(floors=2, fh=5.0, wall="stucco_white", band="brick_red", bandh=0.5, roof="flat", win="curtain"),
    "Student Wellness and Recreation Center": dict(floors=2, fh=5.0, wall="stucco_grey", roof="flat", win="curtain"),
    "Bob and Leona DeArmond Building": dict(floors=2, fh=4.4, wall="stucco_cream", roof="flat", win="ribbon"),
    "Lakeside Center": dict(floors=1, fh=3.8, wall="siding_sage", roof="hip", roof_mat="metal_green", pitch=20, win="house"),
    "Lee Hall Annex": dict(floors=1, fh=3.6, wall="brick_red", roof="gable", roof_mat="shingle_charcoal", pitch=22, win="house"),
    "Industrial Arts": dict(floors=1, fh=4.6, wall="stucco_grey", roof="flat", win="ribbon"),
    "Winton Hall": dict(floors=2, fh=3.8, wall="brick_brown", roof="hip", roof_mat="shingle_charcoal", pitch=22, win="house"),
    "Post Hall": dict(floors=2, fh=3.8, wall="brick_brown", roof="hip", roof_mat="shingle_charcoal", pitch=22, win="house"),
    "Fort Sherman Officers Quarters": dict(floors=2, fh=3.4, wall="siding_cream", roof="gable", roof_mat="shingle_grey", pitch=34, win="house", chimney=True),
    "Fort Sherman Powder Magazine": dict(floors=1, fh=3.2, wall="brick_red", roof="hip", roof_mat="shingle_grey", pitch=28, win="none"),
    "Paul Bunyan Restaurant": dict(floors=1, fh=3.5, wall="siding_barn", roof="gable", roof_mat="metal_red", pitch=18, win="house"),
}
