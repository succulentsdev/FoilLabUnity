# hero_M_shelter_island_a.py: Point Loma / Shelter Island / Harbor Island remaining OSM buildings, batches B08-B16 of Shots/MapAudit/remaining (about 288 listed ways + the unlisted
# neighbours their keep-outs swallow). One hero per tight cluster (<12 m apart); each keep-out is the cluster's minimum rotated box + 1.5 m, local frame x along the long axis
# (heading = compass of the axis). Rings are the true OSM footprints (bay.osm, metres in the cluster frame). Per building: houses (detached / small) get hip or gable roofs
# on a fitted rectangle, window rows + garage door + balcony rail on bay-facing walls, chimneys; mid/high rises get plinth, window bands, piers, cornice, plant; industrial sheds
# get metal walls, roll-up doors and a low pitched roof; round footprints become tanks; bunkers get a door and earth-coloured roof. Detail only on walls facing the water.
# Self-contained (_hm_ helpers). SD_HERO_MODULES=hero_M_shelter_island_a.py for an isolated build.
def _hm_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _hm_fit(ring):
    """Min-area rotated rectangle: (cx, cy, ang, hx, hy), hx >= hy."""
    best = None
    n = len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]
        ang = math.atan2(b[1] - a[1], b[0] - a[0]); c, s = math.cos(-ang), math.sin(-ang)
        q = [((x * c - y * s), (x * s + y * c)) for x, y in ring]
        x0, x1 = min(p[0] for p in q), max(p[0] for p in q); y0, y1 = min(p[1] for p in q), max(p[1] for p in q)
        ar = (x1 - x0) * (y1 - y0)
        if best is None or ar < best[0]: best = (ar, ang, x0, x1, y0, y1)
    _, ang, x0, x1, y0, y1 = best
    mx, my = (x0 + x1) / 2, (y0 + y1) / 2; c, s = math.cos(ang), math.sin(ang)
    cx, cy = mx * c - my * s, mx * s + my * c; hx, hy = (x1 - x0) / 2, (y1 - y0) / 2
    if hy > hx: hx, hy = hy, hx; ang += math.pi / 2
    return cx, cy, ang, hx, hy

def _hm_edges(ring, bay, thr=-0.2, minlen=2.0):
    bx, by = math.sin(math.radians(bay)), math.cos(math.radians(bay)); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if n[0] * bx + n[1] * by < thr: continue
        out.append((a, b, L, t, n))
    return out

def _hm_pt(a, t, n):
    return lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)

def _hm_off(ring, d):
    n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nr(a, b):
            l = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0
            return ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        n1, n2 = nr(p0, p1), nr(p1, p2)
        k = d / max(0.35, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _hm_quadv(h, g, P, u0, u1, z0, z1, o):
    h.quad(g, P(u0, o, z0), P(u1, o, z0), P(u1, o, z1), P(u0, o, z1))

def _hm_roof_rect(h, cx, cy, ang, hx, hy, z0, rise, over, hipped, rg, eg):
    """Hip / gable roof on a rectangle (ridge along the long axis)."""
    c, s = math.cos(ang), math.sin(ang)
    T = lambda x, y, z: (cx + c * x - s * y, cy + s * x + c * y, z)
    Hx, Hy = hx + over, hy + over
    L = max(0.0, Hx - Hy * 0.95) if hipped else Hx
    A, B, C, D = T(-Hx, -Hy, z0 - 0.25), T(Hx, -Hy, z0 - 0.25), T(Hx, Hy, z0 - 0.25), T(-Hx, Hy, z0 - 0.25)
    R1, R2 = T(-L, 0, z0 + rise), T(L, 0, z0 + rise)
    h.poly(rg, [A, B, R2, R1]); h.poly(rg, [C, D, R1, R2])
    if hipped:
        h.poly(rg, [B, C, R2]); h.poly(rg, [D, A, R1])
    else:
        h.poly(eg, [T(hx, -hy, z0), T(hx, hy, z0), R2]); h.poly(eg, [T(-hx, hy, z0), T(-hx, -hy, z0), R1])
    # fascia
    h.quad("paint", T(-Hx, -Hy, z0 - 0.45), T(Hx, -Hy, z0 - 0.45), T(Hx, -Hy, z0 - 0.2), T(-Hx, -Hy, z0 - 0.2))
    h.quad("paint", T(Hx, Hy, z0 - 0.45), T(-Hx, Hy, z0 - 0.45), T(-Hx, Hy, z0 - 0.2), T(Hx, Hy, z0 - 0.2))
    return T

def _hm_windows(h, ring, bay, z0, z1, fl, seg, tones, sill=0.9, head=0.7, inset=0.08, skip_ground=False, trim=None):
    tot = sum(w for _, w in tones)
    for a, b, L, t, n in _hm_edges(ring, bay, -0.2, 3.0):
        P = _hm_pt(a, t, n)
        ns = max(1, int(round((L - 1.2) / seg)))
        z = z0
        while z + fl <= z1 + 1e-6:
            for k in range(ns):
                u0 = 0.7 + (L - 1.4) * k / ns; u1 = 0.7 + (L - 1.4) * (k + 1) / ns - 0.9
                if u1 - u0 < 0.5: continue
                r = _hm_hash(a[0] + u0, a[1], z) % tot; g = tones[-1][0]; acc = 0
                for gg, w in tones:
                    acc += w
                    if r < acc: g = gg; break
                _hm_quadv(h, g, P, u0, u1, z + sill, z + fl - head, inset)
                if trim:
                    _hm_quadv(h, trim, P, u0 - 0.12, u0, z + sill - 0.1, z + fl - head + 0.1, inset + 0.03)
                    _hm_quadv(h, trim, P, u1, u1 + 0.12, z + sill - 0.1, z + fl - head + 0.1, inset + 0.03)
                    h.quad(trim, P(u0 - 0.12, inset + 0.12, z + sill - 0.12), P(u1 + 0.12, inset + 0.12, z + sill - 0.12), P(u1 + 0.12, inset, z + sill - 0.04), P(u0 - 0.12, inset, z + sill - 0.04))
            z += fl

def _hm_ledge(h, g, ring, bay, z, thick, d, thr=-0.2):
    for a, b, L, t, n in _hm_edges(ring, bay, thr, 3.0):
        A = (a[0] + n[0] * d, a[1] + n[1] * d); B = (b[0] + n[0] * d, b[1] + n[1] * d)
        h.quad(g, (A[0], A[1], z), (B[0], B[1], z), (B[0], B[1], z + thick), (A[0], A[1], z + thick))
        h.quad(g, (A[0], A[1], z + thick), (B[0], B[1], z + thick), (b[0], b[1], z + thick), (a[0], a[1], z + thick))

def _hm_piers(h, g, ring, bay, z0, z1, sp, w, d, margin=0.3):
    for a, b, L, t, n in _hm_edges(ring, bay, -0.2, 3.0):
        P = _hm_pt(a, t, n)
        nb = max(1, int(round((L - 2 * margin) / sp)))
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
            if k < nb: h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
            if k > 0: h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _hm_rail(h, ring, bay, z, u_lo, u_hi, depth=0.9, hgt=1.0):
    """Balcony slab + glass rail along the longest bay-facing edge, between fractions u_lo..u_hi."""
    es = _hm_edges(ring, bay, 0.2, 4.0)
    if not es: return
    a, b, L, t, n = max(es, key=lambda e: e[2]); P = _hm_pt(a, t, n)
    u0, u1 = L * u_lo, L * u_hi
    h.quad("concrete", P(u0, depth, z), P(u1, depth, z), P(u1, 0, z), P(u0, 0, z))
    h.quad("concrete", P(u0, 0, z - 0.25), P(u1, 0, z - 0.25), P(u1, depth, z - 0.25), P(u0, depth, z - 0.25))
    h.quad("concrete", P(u0, depth, z - 0.25), P(u1, depth, z - 0.25), P(u1, depth, z), P(u0, depth, z))
    h.quad("darkglass", P(u0, depth, z), P(u1, depth, z), P(u1, depth, z + hgt), P(u0, depth, z + hgt))
    h.quad("metal", P(u0, depth, z + hgt), P(u1, depth, z + hgt), P(u1, depth, z + hgt + 0.1), P(u0, depth, z + hgt + 0.1))

_HM_WALL = ("stucco", "sand", "paint", "precast", "stucco", "stone")
_HM_ROOF = ("terracotta", "roof", "terracotta", "metal")

# ---- pitched roofs for L / T / U plans (_rm): decompose a rectilinear plan into overlapping rectangles and give each a hip or gable wing at one common pitch ----------------------------
def _rm_pip(p, ring):
    x, y = p; c = False; n = len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]
        if (a[1] > y) != (b[1] > y) and x < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0]: c = not c
    return c

def _rm_cl(vals, gap=0.8):
    vals = sorted(vals); out = [[vals[0]]]
    for v in vals[1:]:
        if v - out[-1][-1] < gap: out[-1].append(v)
        else: out.append([v])
    return [sum(g) / len(g) for g in out]

def _rm_wings(ring, min_w=2.6, max_wings=6):
    """Overlapping-rectangle cover of a near-rectilinear plan. Returns (wings, uncovered_cells) with wings = [(s0, s1, t0, t1, axis, end0, end1)] in the plan frame (ang, ...),
    main (largest) first, or None when the plan is not a usable L/T/U (not rectilinear, one rectangle, or poorly covered)."""
    ring = ccw(ring); n = len(ring)
    if n < 6: return None
    bi = max(range(n), key=lambda i: math.hypot(ring[(i + 1) % n][0] - ring[i][0], ring[(i + 1) % n][1] - ring[i][1]))
    ang = math.atan2(ring[(bi + 1) % n][1] - ring[bi][1], ring[(bi + 1) % n][0] - ring[bi][0]); c, s = math.cos(ang), math.sin(ang)
    loc = [(p[0] * c + p[1] * s, -p[0] * s + p[1] * c) for p in ring]
    tot = bad = 0.0
    for i in range(n):
        a, b = loc[i], loc[(i + 1) % n]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < 0.8: continue
        e = math.atan2(abs(b[1] - a[1]), abs(b[0] - a[0])); tot += L
        if min(e, math.pi / 2 - e) > 0.21: bad += L
    if bad > 0.15 * tot: return None
    U = _rm_cl([p[0] for p in loc]); V = _rm_cl([p[1] for p in loc])
    if len(U) < 3 and len(V) < 3: return None
    nu, nv = len(U) - 1, len(V) - 1
    ins = [[_rm_pip(((U[i] + U[i + 1]) / 2, (V[j] + V[j + 1]) / 2), loc) for j in range(nv)] for i in range(nu)]
    cov = [[False] * nv for _ in range(nu)]
    parea = abs(area(loc)); rects = []
    for i0 in range(nu):
        for i1 in range(i0, nu):
            for j0 in range(nv):
                for j1 in range(j0, nv):
                    if all(ins[i][j] for i in range(i0, i1 + 1) for j in range(j0, j1 + 1)):
                        w, hh = U[i1 + 1] - U[i0], V[j1 + 1] - V[j0]
                        if min(w, hh) >= min_w: rects.append((w * hh, i0, i1, j0, j1))
    rects.sort(reverse=True); wings = []
    while len(wings) < max_wings:
        pick = None
        for r in rects:
            if any(not cov[i][j] for i in range(r[1], r[2] + 1) for j in range(r[3], r[4] + 1)): pick = r; break
        if pick is None: break
        _, i0, i1, j0, j1 = pick
        newa = sum((U[i + 1] - U[i]) * (V[j + 1] - V[j]) for i in range(i0, i1 + 1) for j in range(j0, j1 + 1) if not cov[i][j])
        if wings and newa < max(6.0, 0.1 * parea): break
        for i in range(i0, i1 + 1):
            for j in range(j0, j1 + 1): cov[i][j] = True
        wings.append([U[i0], U[i1 + 1], V[j0], V[j1 + 1]])
    if not wings: return None
    left = [((U[i], U[i + 1], V[j], V[j + 1])) for i in range(nu) for j in range(nv) if ins[i][j] and not cov[i][j]]
    if sum((q[1] - q[0]) * (q[3] - q[2]) for q in left) > 0.2 * parea: return None
    out = []
    for k, (u0, u1, v0, v1) in enumerate(wings):
        ax = 0 if (u1 - u0) >= (v1 - v0) else 1
        out.append([u0, u1, v0, v1, ax, "hip", "hip"])
    for k in range(1, len(out)):                                           # an end whose hip point lies inside an earlier wing runs only to that wing's ridge
        b = out[k]; wd = min(b[1] - b[0], b[3] - b[2])
        for e in (0, 1):
            lo, hi = (b[0], b[1]) if b[4] == 0 else (b[2], b[3])
            sp = lo + wd / 2 if e == 0 else hi - wd / 2; mid = (b[2] + b[3]) / 2 if b[4] == 0 else (b[0] + b[1]) / 2
            pt = (sp, mid) if b[4] == 0 else (mid, sp)
            for a in out[:k]:
                if a[4] != b[4] and a[0] - 0.05 < pt[0] < a[1] + 0.05 and a[2] - 0.05 < pt[1] < a[3] + 0.05:
                    cen = (a[0] + a[1]) / 2 if b[4] == 0 else (a[2] + a[3]) / 2
                    if e == 0 and hi - cen >= wd and cen > lo + 0.5: b[0 if b[4] == 0 else 2] = cen; b[5] = "bury"
                    elif e == 1 and cen - lo >= wd and cen < hi - 0.5: b[1 if b[4] == 0 else 3] = cen; b[6] = "bury"
                    break
    return ang, out, left

def _rm_rise(plan, H, cap=4.0):
    """(pitch, main rise): one pitch for every wing, set by the main (largest) wing's half width."""
    _, wg, _ = plan; w = wg[0]; hw = min(w[1] - w[0], w[3] - w[2]) / 2
    rise = min(max(0.33 * 2 * hw, 1.6), cap, 0.36 * H)
    return rise / max(hw, 0.5), rise

def _rm_roof(h, plan, z0, pitch, roofg, wallg, gable=False, ov=0.4):
    """Hip / gable wings over a plan from _rm_wings: eave plane at z, one pitch; leftover cells get a flat deck at z."""
    ang, wg, left = plan; c, s = math.cos(ang), math.sin(ang); gable = gable and len(wg) <= 2; ov = min(ov, 0.3)   # gable ends only on simple L / T plans; a short eave stays inside the keep-out pad
    for k, (u0, u1, v0, v1, ax, e0, e1) in enumerate(wg):
        if ax == 0: s0, s1, t0, t1 = u0, u1, v0, v1
        else: s0, s1, t0, t1 = v0, v1, -u1, -u0                              # ridge along +v: (s, t) = (v, -u) keeps the winding
        z = z0 + 0.04 * k                                                    # each wing a hair above the last: parallel wings never share a roof plane (z-fighting)
        w = (t1 - t0) / 2; tc = (t0 + t1) / 2; rise = pitch * w; zr = z + rise; ez = z - ov * pitch
        m0 = e0 if e0 == "bury" else ("gable" if gable and (s1 - s0) >= 1.25 * 2 * w else "hip")
        m1 = e1 if e1 == "bury" else ("gable" if gable and (s1 - s0) >= 1.25 * 2 * w else "hip")
        def Q(ss, tt, zz):
            if ax == 0: x, y = ss, tt
            else: x, y = -tt, ss
            return (x * c - y * s, x * s + y * c, zz)
        hw = w + ov
        a0 = s0 - (ov if m0 != "bury" else 0.0); a1 = s1 + (ov if m1 != "bury" else 0.0)
        r0 = s0 + (w if m0 == "hip" else 0.0); r1 = s1 - (w if m1 == "hip" else 0.0)
        if r1 - r0 < 0.3: r0 = r1 = (s0 + s1) / 2
        o = tc
        h.quad(roofg, Q(a0, o - hw, ez), Q(a1, o - hw, ez), Q(r1, o, zr), Q(r0, o, zr))
        h.quad(roofg, Q(a1, o + hw, ez), Q(a0, o + hw, ez), Q(r0, o, zr), Q(r1, o, zr))
        if m1 == "hip": h.poly(roofg, [Q(a1, o - hw, ez), Q(a1, o + hw, ez), Q(r1, o, zr)])
        elif m1 == "gable": h.poly(wallg, [Q(s1 - 0.28, o - w, z - 0.1), Q(s1 - 0.28, o + w, z - 0.1), Q(s1 - 0.28, o, zr - 0.1)])
        if m0 == "hip": h.poly(roofg, [Q(a0, o + hw, ez), Q(a0, o - hw, ez), Q(r0, o, zr)])
        elif m0 == "gable": h.poly(wallg, [Q(s0 + 0.28, o + w, z - 0.1), Q(s0 + 0.28, o - w, z - 0.1), Q(s0 + 0.28, o, zr - 0.1)])
    for u0, u1, v0, v1 in left:
        P = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
        h.poly(roofg, [(x * c - y * s, x * s + y * c, z0 + 0.02) for x, y in P])

def _rm_ctr(plan):
    """World (x, y, ridge angle) of the main wing's centre."""
    ang, wg, _ = plan; u0, u1, v0, v1, ax = wg[0][:5]; x, y = (u0 + u1) / 2, (v0 + v1) / 2; c, s = math.cos(ang), math.sin(ang)
    return x * c - y * s, x * s + y * c, ang + (0.0 if ax == 0 else math.pi / 2)

def _hm_house(h, ring, H, bay, rid, tag):
    sd = _hm_hash(rid)
    wall = _HM_WALL[sd % len(_HM_WALL)]; rg = _HM_ROOF[(sd >> 3) % len(_HM_ROOF)]
    cx, cy, ang, hx, hy = _hm_fit(ring)
    fill = abs(area(ring)) / max(1.0, 4 * hx * hy)
    fl = 3.0
    plan = _rm_wings(ring) if (len(ring) >= 6 and fill < 0.94 and H >= 5.0) else None    # L / T / U plan: hip or gable wings
    if plan:
        pitch, rise = _rm_rise(plan, H); Hw = max(3.0, H - rise)
        floors = max(1, int(Hw // fl)); Hw = floors * fl + 0.3 if Hw > 3.6 else Hw
        h.prism(wall, ring, SK, Hw, top=False)
        _rm_roof(h, plan, Hw, pitch, rg, wall, gable=(sd >> 6) % 3 == 0)
        wr = ring
    elif fill > 0.72 and hy > 3.0 and H >= 5.0:
        rise = min(3.6, max(1.2, hy * 0.42)); Hw = max(3.0, H - rise)
        floors = max(1, int(Hw // fl)); Hw = floors * fl + 0.3 if Hw > 3.6 else Hw
        h.prism(wall, ring, SK, Hw, top=False)
        _hm_roof_rect(h, cx, cy, ang, hx, hy, Hw, rise, 0.45, (sd >> 6) % 3 != 0, rg, wall)
        wr = ring
    else:
        Hw = max(3.0, H - 0.4); floors = max(1, int(Hw // fl))
        h.prism(wall, ring, SK, Hw, top=False)
        h.prism("roof", ring, Hw - 0.02, Hw, top=True)
        h.prism("concrete", _hm_off(ring, 0.1), Hw, Hw + 0.5, top=False)
        wr = ring
    _hm_windows(h, wr, bay, 0.2, Hw, fl, 2.8, [("window", 3), ("darkglass", 2)], 0.9, 0.7, 0.08, trim="paint" if sd % 3 else None)
    es = _hm_edges(wr, bay, 0.2, 5.0)
    if es:
        a, b, L, t, n = max(es, key=lambda e: e[2]); P = _hm_pt(a, t, n)
        if L > 7:   # garage door + front door
            gu = L * (0.18 + 0.2 * ((sd >> 4) % 2))
            _hm_quadv(h, "metal", P, gu, gu + 2.8, 0.0, 2.2, 0.12)
            _hm_quadv(h, "paint", P, gu - 0.2, gu, 0.0, 2.35, 0.1); _hm_quadv(h, "paint", P, gu + 2.8, gu + 3.0, 0.0, 2.35, 0.1)
            _hm_quadv(h, "paint", P, gu - 0.2, gu + 3.0, 2.2, 2.4, 0.1)
            du = L * 0.72; _hm_quadv(h, "wood", P, du, du + 1.0, 0.0, 2.1, 0.1)
        if floors >= 2 and L > 7 and (sd >> 2) % 2 == 0:
            _hm_rail(h, wr, bay, fl + 0.2, 0.4, 0.8)
    if (plan or (fill > 0.72 and hy > 3.0)) and (sd >> 9) % 3 == 0:   # chimney
        if plan: cx, cy, ang = _rm_ctr(plan); hx, hy = 4.0, 2.0
        c, s = math.cos(ang), math.sin(ang); x = hx * 0.3; y = hy * 0.35
        h.obox("stone", cx + c * x - s * y, cy + s * x + c * y, ang, 0.35, 0.35, Hw, Hw + rise + 1.0)

def _hm_mid(h, ring, H, bay, rid, tag, A):
    sd = _hm_hash(rid)
    walls = ("precast", "concrete", "stucco", "paint", "sand", "stone")
    wall = walls[sd % len(walls)]
    fl = 3.6 if H > 10 else 3.3
    z0 = 0.0
    lobby = min(4.2, H * 0.3)
    h.prism("darkglass" if H > 12 else "paint", ring, SK, lobby, top=False)
    _hm_piers(h, "stone" if H > 12 else "concrete", ring, bay, 0.0, lobby, 4.8, 0.5, 0.3)
    h.prism("stone", _hm_off(ring, 0.3), lobby, lobby + 0.55, top=False)
    zs = lobby + 0.55; zt = H - 0.8
    h.prism(wall, ring, zs, zt, top=False)
    tones = [("window", 3), ("darkglass", 3), ("glass", 1)] if H > 14 else [("window", 4), ("darkglass", 2)]
    _hm_windows(h, ring, bay, zs + 0.2, zt, fl, 3.8 if A < 900 else 4.6, tones, 0.9, 0.7, 0.08, trim="concrete" if sd % 2 else None)
    _hm_piers(h, "paint" if sd % 3 else "steel", ring, bay, zs, zt, 6.0, 0.4, 0.25)
    z = zs + fl
    while z < zt - 0.3:
        _hm_ledge(h, "concrete", ring, bay, z - 0.15, 0.25, 0.22); z += fl
    h.prism("stone", _hm_off(ring, 0.4), zt, H, top=False)
    h.prism("roof", ring, H - 0.02, H, top=True)
    if (sd >> 4) % 2 == 0 and floors_ok(H):
        _hm_rail(h, ring, bay, zs + fl + 0.2, 0.15, 0.45)
    cx, cy = centroid(ring); xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    k = 2 if A > 500 else 1
    for i in range(k):
        h.obox("metal" if i % 2 else "concrete", cx + (i - (k - 1) / 2) * min(8.0, (max(xs) - min(xs)) * 0.25), cy, 0.0, 1.9, 1.5, H, H + 1.6 + 0.6 * (i % 2))

def floors_ok(H): return H > 7.5

def _hm_shed(h, ring, H, bay, rid, tag, A):
    sd = _hm_hash(rid)
    wall = ("metal", "concrete", "precast", "metal")[sd % 4]
    cx, cy, ang, hx, hy = _hm_fit(ring)
    fill = abs(area(ring)) / max(1.0, 4 * hx * hy)
    wh = H - (1.3 if fill > 0.75 else 0.0)
    h.prism(wall, ring, SK, wh, top=False)
    h.prism("concrete", ring, 0.0, 0.9, top=False)
    for a, b, L, t, n in _hm_edges(ring, bay, -0.2, 6.0):
        P = _hm_pt(a, t, n)
        nb = max(1, int((L - 3) // 10)); sp = (L - 3) / nb
        for k in range(nb):
            u = 1.5 + sp * k + sp * 0.5 - 2.0
            _hm_quadv(h, "darkglass", P, u, u + 4.0, 0.2, min(4.6, wh - 0.8), 0.1)
            _hm_quadv(h, "steel", P, u - 0.25, u + 4.25, min(4.6, wh - 0.8), min(4.6, wh - 0.8) + 0.3, 0.12)
        if wh > 6.0:
            _hm_windows(h, [a, b], bay, 0.0, 0.0, 1, 1, [("window", 1)])
            P2 = P
            for k in range(int((L - 2) // 5.0)):
                u = 1.5 + k * 5.0
                _hm_quadv(h, "window", P2, u, u + 3.0, wh - 2.2, wh - 0.9, 0.08)
        _hm_ledge(h, "steel", [a, b], bay, wh - 0.5, 0.25, 0.15)
    _hm_piers(h, "steel", ring, bay, 0.0, wh, 6.0, 0.3, 0.2)
    if fill > 0.75 and hy > 4:
        _hm_roof_rect(h, cx, cy, ang, hx, hy, wh, min(1.6, hy * 0.12), 0.3, False, "roof", wall)
    else:
        h.prism("roof", ring, wh - 0.02, wh, top=True); h.prism("concrete", _hm_off(ring, 0.1), wh, wh + 0.5, top=False)
    if A > 600:
        c, s = math.cos(ang), math.sin(ang)
        h.obox("metal", cx + c * hx * 0.2, cy + s * hx * 0.2, ang, 2.5, 1.6, wh + 1.2, wh + 2.8)

def _hm_tank(h, ring, H, rid):
    cx, cy = centroid(ring); r = sum(math.hypot(p[0] - cx, p[1] - cy) for p in ring) / len(ring)
    n = 20; rg = ngon(cx, cy, r, n)
    hh = max(H, 6.0)
    h.prism("steel", rg, SK, hh, top=False)
    h.prism("paint", ngon(cx, cy, r + 0.12, n), hh * 0.45, hh * 0.5, top=False)
    h.prism("metal", ngon(cx, cy, r + 0.2, n), hh - 0.3, hh, top=False)
    h.pyramid("roof", ngon(cx, cy, r, n), hh, hh + max(0.8, r * 0.12))
    h.beam("metal", (cx + r * 0.95, cy, 0.5), (cx + r * 0.95, cy, hh + 0.3), 0.18)   # ladder stack

def _hm_bunker(h, ring, H, bay, rid):
    cx, cy, ang, hx, hy = _hm_fit(ring)
    h.prism("concrete", ring, SK, max(H, 3.0), top=False)
    h.prism("sand", _hm_off(ring, -0.5), max(H, 3.0) - 0.05, max(H, 3.0) + 0.6, top=True)
    for a, b, L, t, n in _hm_edges(ring, bay, 0.3, 4.0)[:1]:
        P = _hm_pt(a, t, n); u = L * 0.5 - 1.2
        _hm_quadv(h, "darkglass", P, u, u + 2.4, 0.0, 2.6, 0.1)
        _hm_quadv(h, "steel", P, u - 0.3, u + 2.7, 2.6, 2.9, 0.15)

def _hm_build(h, m):
    ring = ccw([tuple(p) for p in m["ring"]]); H = m["H"]; A = abs(area(ring)); tag = m["tag"]; rid = m["id"]
    bay = m["bay"] - h.heading + 90.0
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    per = sum(math.hypot(ring[i][0] - ring[i - 1][0], ring[i][1] - ring[i - 1][1]) for i in range(len(ring)))
    circ = 4 * math.pi * A / max(per * per, 1.0)
    if len(ring) >= 10 and circ > 0.88 and A > 120: _hm_tank(h, ring, H, rid)
    elif tag == "bunker": _hm_bunker(h, ring, H, bay, rid)
    elif (tag in ("detached", "house", "residential", "barn") and A < 330) or (A < 260 and H < 9.5): _hm_house(h, ring, H, bay, rid, tag)
    elif A > 650 and H <= 14.5: _hm_shed(h, ring, H, bay, rid, tag, A)
    else: _hm_mid(h, ring, H, bay, rid, tag, A)

def _hm_hero(d, i):
    m0 = d["m"][0]
    h = Hero("Point Loma Shore Block %d (OSM %d%s)" % (i, m0["id"], "+%d" % (len(d["m"]) - 1) if len(d["m"]) > 1 else ""), d["lat"], d["lon"], d["hd"], d["kx"], d["ky"])
    for m in d["m"]: _hm_build(h, m)

_HM = [
{"lat":32.665896,"lon":-117.241346,"hd":354.0,"kx":21.6,"ky":19.1,"m":[{"id":337276213,"ring":[[-8.5,-17.6],[-20.1,-17.6],[-20.1,14.4],[-7.9,14.4],[-7.9,17.2],[-4.3,17.2],[-4.3,14.4],[0.3,14.4],[0.3,17.6],[4.8,17.6],[4.8,8.4],[2.9,8.4],[2.9,6.2],[-8.5,6.2]],"H":11.2,"bay":175,"tag":"yes"},{"id":337111733,"ring":[[20.1,-3.8],[0.6,-11.6],[-4.2,0.3],[15.3,8.1]],"H":9.9,"bay":175,"tag":"yes"}]},
{"lat":32.681978,"lon":-117.239263,"hd":19.6,"kx":22.2,"ky":13.6,"m":[{"id":1308100698,"ring":[[-20.7,11.3],[3.5,11.3],[3.5,12.1],[20.7,12.1],[20.7,7.8],[18.5,7.8],[18.6,-11.5],[14.1,-11.5],[14.1,-12.1],[10.9,-12.1],[10.9,-10.4],[9.6,-10.4],[9.6,-9.9],[-3.4,-9.9],[-3.4,-11.1],[-20.7,-11.1]],"H":9.8,"bay":104,"tag":"yes"}]},
{"lat":32.680013,"lon":-117.247541,"hd":179.7,"kx":25.2,"ky":19.4,"m":[{"id":1308100600,"ring":[[23.7,-4.5],[23.1,-5.1],[23.7,-5.8],[14.7,-11.3],[13.2,-11.2],[13.2,-12.1],[4.5,-12.1],[4.6,-11.7],[-5.9,-11.7],[-5.9,-14.3],[-8.9,-14.3],[-8.9,-15.6],[-4.4,-15.6],[-4.4,-17.9],[-16.6,-17.9],[-16.6,-12.3],[-23.0,-12.3],[-23.0,0.5],[-23.7,0.5],[-23.7,17.9],[14.8,17.9],[14.8,2.5],[18.1,4.6]],"H":15.4,"bay":245,"tag":"yes"}]},
{"lat":32.677955,"lon":-117.246705,"hd":90.3,"kx":22.3,"ky":9.0,"m":[{"id":438087264,"ring":[[-20.8,-7.5],[-20.8,7.5],[20.8,7.5],[20.8,-7.5]],"H":12.1,"bay":247,"tag":"yes"}]},
{"lat":32.667306,"lon":-117.244047,"hd":159.6,"kx":41.7,"ky":19.4,"m":[{"id":337276222,"ring":[[-40.2,-13.6],[-40.2,12.0],[-30.6,12.0],[-30.6,17.9],[-16.7,17.9],[-16.7,-17.9],[-29.3,-17.9],[-29.3,-13.6]],"H":9.7,"bay":240,"tag":"yes"},{"id":455841162,"ring":[[-5.6,-1.4],[-5.4,12.9],[17.5,12.7],[17.4,-1.6]],"H":12.5,"bay":235,"tag":"yes"},{"id":337276224,"ring":[[22.7,12.7],[40.2,11.7],[39.4,-3.5],[21.8,-2.5]],"H":8.2,"bay":232,"tag":"yes"}]},
{"lat":32.679896,"lon":-117.241136,"hd":27.4,"kx":23.1,"ky":12.4,"m":[{"id":438087267,"ring":[[-16.1,10.9],[21.6,10.9],[21.6,-10.9],[-21.6,-10.9],[-21.6,-4.8],[-16.1,-4.8]],"H":9.5,"bay":95,"tag":"yes"}]},
{"lat":32.677346,"lon":-117.246237,"hd":351.1,"kx":20.6,"ky":20.5,"m":[{"id":438087254,"ring":[[-3.7,-18.8],[-9.9,-16.4],[-14.9,-12.0],[-18.1,-6.2],[-19.1,0.3],[-17.9,6.8],[-14.5,12.5],[-9.4,16.7],[-3.2,19.0],[3.4,19.0],[9.0,17.1],[13.8,13.5],[17.3,8.7],[19.1,3.1],[19.1,-2.8],[17.3,-8.5],[13.9,-13.3],[9.2,-16.9],[2.9,-19.0]],"H":11.2,"bay":250,"tag":"yes"}]},
{"lat":32.682134,"lon":-117.241134,"hd":160.3,"kx":14.0,"ky":9.8,"m":[{"id":438087271,"ring":[[-12.5,8.3],[12.5,8.3],[12.5,-8.3],[-12.5,-8.3]],"H":9.4,"bay":104,"tag":"yes"}]},
{"lat":32.665977,"lon":-117.242896,"hd":278.5,"kx":6.6,"ky":6.0,"m":[{"id":337111728,"ring":[[-5.0,-4.5],[-5.1,-0.4],[-5.1,4.5],[4.0,4.5],[4.0,-1.9],[5.1,-1.9],[5.1,-4.5]],"H":9.8,"bay":206,"tag":"barn"}]},
{"lat":32.6807,"lon":-117.248337,"hd":253.6,"kx":9.2,"ky":6.8,"m":[{"id":1308100620,"ring":[[-6.8,-5.3],[-6.8,-4.3],[-5.9,-4.3],[-5.9,-3.2],[-7.7,-3.2],[-7.6,4.7],[-6.5,4.7],[-6.5,5.3],[5.1,5.3],[7.7,-2.7],[0.3,-5.3]],"H":9.6,"bay":245,"tag":"yes"}]},
{"lat":32.665382,"lon":-117.242779,"hd":187.0,"kx":8.2,"ky":7.8,"m":[{"id":337111729,"ring":[[-6.7,-6.3],[-6.7,-1.5],[-4.5,-1.5],[-4.5,6.3],[3.8,6.3],[3.8,4.0],[5.4,4.0],[5.4,0.4],[4.0,0.4],[4.0,-2.1],[6.7,-2.1],[6.7,-6.3]],"H":8.7,"bay":199,"tag":"house"}]},
{"lat":32.679073,"lon":-117.247448,"hd":179.6,"kx":28.2,"ky":16.1,"m":[{"id":1308100599,"ring":[[26.7,-0.4],[26.7,-6.4],[9.7,-14.6],[0.3,-14.6],[0.3,-10.7],[-26.5,-10.7],[-26.5,-6.0],[-24.0,-6.0],[-24.0,7.1],[-26.7,7.1],[-26.7,14.6],[0.3,14.6],[0.3,-0.4]],"H":12.4,"bay":244,"tag":"yes"}]},
{"lat":32.677421,"lon":-117.242052,"hd":234.7,"kx":21.1,"ky":18.7,"m":[{"id":438087250,"ring":[[19.5,-13.0],[-4.5,-17.2],[-6.3,-6.7],[17.7,-2.5]],"H":12.6,"bay":121,"tag":"yes"},{"id":438087251,"ring":[[19.6,4.8],[6.2,4.8],[6.2,6.6],[-19.6,6.6],[-19.6,17.2],[19.6,17.2]],"H":9.1,"bay":108,"tag":"yes"}]},
{"lat":32.665357,"lon":-117.242474,"hd":276.7,"kx":8.6,"ky":7.6,"m":[{"id":337111730,"ring":[[6.2,-6.1],[1.8,-6.1],[1.8,-4.3],[-4.4,-4.3],[-4.4,-3.5],[-7.1,-3.5],[-7.1,4.0],[-3.6,4.0],[-3.6,6.1],[0.1,6.1],[0.1,4.3],[6.2,4.3],[6.2,3.1],[7.1,3.1],[7.1,-2.8],[6.2,-2.8]],"H":8.2,"bay":192,"tag":"house"}]},
{"lat":32.679163,"lon":-117.244101,"hd":13.2,"kx":34.2,"ky":15.0,"m":[{"id":1308100694,"ring":[[4.9,3.7],[5.6,7.6],[3.1,8.1],[-1.6,8.1],[-1.6,7.3],[-8.2,7.3],[-7.3,13.5],[7.1,13.5],[32.7,9.0],[30.9,-0.8]],"H":10.0,"bay":251,"tag":"yes"},{"id":1308100693,"ring":[[-32.7,4.1],[-32.6,7.7],[-9.4,7.3],[-9.5,3.7]],"H":9.4,"bay":252,"tag":"yes"},{"id":1308100692,"ring":[[5.5,-9.4],[1.6,-13.5],[-7.0,-5.3],[-3.1,-1.2]],"H":8.7,"bay":250,"tag":"yes"}]},
{"lat":32.667501,"lon":-117.240295,"hd":109.3,"kx":7.5,"ky":5.6,"m":[{"id":1308100580,"ring":[[-6.0,4.1],[6.0,4.1],[6.0,-4.1],[-6.0,-4.1]],"H":9.7,"bay":154,"tag":"yes"}]},
{"lat":32.685544,"lon":-117.24926,"hd":250.3,"kx":13.9,"ky":12.5,"m":[{"id":1308101814,"ring":[[12.4,-11.0],[-12.4,-11.0],[-12.4,11.0],[12.4,11.0]],"H":10.6,"bay":234,"tag":"yes"}]},
{"lat":32.67899,"lon":-117.24591,"hd":152.9,"kx":20.6,"ky":20.5,"m":[{"id":438087258,"ring":[[9.4,16.7],[14.5,12.5],[17.9,6.8],[19.1,0.3],[18.1,-6.2],[14.9,-12.0],[9.9,-16.4],[3.7,-18.8],[-2.9,-19.0],[-9.2,-16.9],[-13.9,-13.3],[-17.3,-8.5],[-19.1,-2.9],[-19.1,3.1],[-17.3,8.7],[-13.8,13.5],[-9.0,17.1],[-3.4,19.0],[3.2,19.0]],"H":10.6,"bay":249,"tag":"yes"}]},
{"lat":32.68043,"lon":-117.246636,"hd":269.5,"kx":22.6,"ky":8.2,"m":[{"id":1308100604,"ring":[[17.8,-6.7],[-17.7,-6.7],[-17.7,-0.9],[-21.1,-0.9],[-21.1,6.7],[21.1,6.7],[21.1,-1.1],[17.8,-1.1]],"H":12.0,"bay":248,"tag":"yes"}]},
{"lat":32.665154,"lon":-117.242663,"hd":184.0,"kx":6.2,"ky":6.0,"m":[{"id":337276214,"ring":[[-4.6,-4.5],[-4.7,4.5],[4.7,4.5],[4.7,-4.5]],"H":9.2,"bay":195,"tag":"yes"}]},
{"lat":32.683775,"lon":-117.240647,"hd":70.0,"kx":9.6,"ky":6.2,"m":[{"id":1308100724,"ring":[[-8.1,-4.7],[-8.1,4.7],[8.1,4.7],[8.1,-4.7]],"H":9.5,"bay":100,"tag":"yes"}]},
{"lat":32.683726,"lon":-117.248572,"hd":77.2,"kx":7.7,"ky":5.3,"m":[{"id":1308101570,"ring":[[-6.2,3.8],[6.2,3.8],[6.2,-3.8],[-6.2,-3.8]],"H":8.0,"bay":234,"tag":"yes"}]},
{"lat":32.67784,"lon":-117.243995,"hd":277.2,"kx":10.4,"ky":8.3,"m":[{"id":438087252,"ring":[[8.9,6.8],[8.9,-6.8],[-8.9,-6.8],[-8.9,6.8]],"H":9.2,"bay":253,"tag":"yes"}]},
{"lat":32.680416,"lon":-117.240874,"hd":0.9,"kx":31.4,"ky":21.7,"m":[{"id":438087269,"ring":[[-29.8,-1.0],[-11.5,-1.1],[-11.6,-20.2],[-29.9,-20.1]],"H":12.2,"bay":95,"tag":"yes"},{"id":438087268,"ring":[[-3.7,20.2],[29.9,20.2],[29.9,-7.9],[-3.7,-7.9]],"H":9.2,"bay":98,"tag":"yes"}]},
{"lat":32.681016,"lon":-117.241022,"hd":1.1,"kx":21.7,"ky":14.5,"m":[{"id":438087270,"ring":[[20.2,13.0],[20.2,-0.2],[6.4,-0.3],[6.4,-8.1],[-2.3,-8.1],[-2.3,-13.0],[-12.2,-13.0],[-12.2,-1.8],[-20.2,-1.8],[-20.2,13.0]],"H":9.1,"bay":101,"tag":"yes"}]},
{"lat":32.684236,"lon":-117.236516,"hd":65.8,"kx":56.4,"ky":22.5,"m":[{"id":1177652822,"ring":[[50.1,21.0],[54.9,5.4],[-17.3,-21.0],[-24.1,-4.8]],"H":13.5,"bay":106,"tag":"residential"},{"id":1308100975,"ring":[[-43.5,21.0],[-35.0,-3.1],[-46.3,-7.2],[-54.9,16.9]],"H":9.4,"bay":106,"tag":"yes"}]},
{"lat":32.683387,"lon":-117.237274,"hd":29.7,"kx":22.6,"ky":9.5,"m":[{"id":1308100706,"ring":[[-20.8,8.0],[-9.5,7.8],[-9.6,7.1],[6.2,6.8],[6.3,8.0],[11.1,7.9],[11.1,6.6],[21.1,6.4],[20.8,-6.9],[0.6,-6.5],[0.6,-8.0],[-13.2,-7.8],[-13.1,-5.7],[-21.1,-5.5]],"H":9.1,"bay":111,"tag":"yes"}]},
{"lat":32.684585,"lon":-117.235577,"hd":223.5,"kx":24.5,"ky":11.3,"m":[{"id":1177652658,"ring":[[-23.0,-1.1],[-22.6,7.7],[-13.5,7.7],[-13.2,9.8],[23.0,9.8],[21.5,-6.9],[-10.3,-1.6],[-11.2,-9.8],[-15.1,-8.4],[-14.7,-0.6]],"H":8.9,"bay":105,"tag":"residential"}]},
{"lat":32.6845,"lon":-117.241143,"hd":15.5,"kx":28.3,"ky":16.1,"m":[{"id":1308100733,"ring":[[-17.8,-14.6],[-17.7,-11.5],[-24.0,-11.5],[-24.0,-0.6],[-26.8,-0.6],[-26.8,6.7],[-24.0,6.7],[-24.0,14.6],[26.8,14.6],[26.7,-6.8],[24.0,-6.8],[24.0,-7.4],[23.7,-8.1],[22.8,-8.6],[21.9,-8.8],[21.1,-8.3],[20.5,-7.6],[20.4,-7.0],[13.9,-7.0],[13.8,-14.6]],"H":14.9,"bay":93,"tag":"yes"},{"id":1308100732,"ring":[[-27.1,-2.9],[-32.9,-3.0],[-32.9,0.5],[-27.1,0.6]],"H":5.0,"bay":96,"tag":"yes"}]},
{"lat":32.6859,"lon":-117.240026,"hd":329.1,"kx":84.9,"ky":18.6,"m":[{"id":1308100999,"ring":[[83.0,3.2],[81.3,3.3],[81.1,0.9],[72.6,1.3],[72.7,3.8],[53.9,4.7],[53.5,-2.6],[59.9,-3.0],[64.8,-3.2],[72.4,-3.6],[72.1,-9.1],[72.0,-11.2],[71.8,-16.4],[52.8,-15.4],[52.7,-16.3],[38.7,-15.4],[39.0,-10.9],[34.0,-10.8],[33.8,-15.7],[8.9,-15.6],[8.9,-17.1],[2.2,-16.8],[2.2,-15.6],[-22.5,-15.6],[-22.5,-11.1],[-25.7,-11.0],[-25.9,17.1],[-20.2,17.1],[-14.2,17.1],[-14.1,-2.1],[-10.3,-2.2],[-1.7,-2.4],[-1.6,-0.6],[-1.5,17.0],[1.6,17.0],[10.0,17.0],[10.1,1.1],[22.5,0.9],[22.5,17.1],[34.2,16.9],[34.4,-3.2],[39.5,-3.4],[39.6,-0.9],[40.2,-0.9],[40.3,1.0],[44.5,0.8],[44.9,8.6],[45.0,10.9],[45.1,14.5],[83.4,12.5],[83.3,9.0],[83.2,6.9]],"H":12.6,"bay":76,"tag":"yes"},{"id":1308100997,"ring":[[-81.6,6.7],[-66.1,4.5],[-65.6,7.5],[-46.8,4.8],[-47.2,1.8],[-37.7,0.5],[-39.5,-12.4],[-40.2,-12.3],[-40.5,-14.8],[-52.5,-13.1],[-52.6,-14.3],[-71.1,-11.7],[-70.9,-10.5],[-82.9,-8.8],[-82.5,-6.3],[-83.4,-6.2]],"H":12.4,"bay":84,"tag":"yes"},{"id":1308100998,"ring":[[-50.2,21.2],[-50.5,19.0],[-49.8,19.0],[-50.1,16.4],[-50.8,16.5],[-51.2,14.2],[-65.5,16.1],[-64.5,23.2]],"H":5.0,"bay":85,"tag":"yes"},{"id":1308101000,"ring":[[38.8,12.6],[34.6,13.1],[35.1,17.8],[39.3,17.3]],"H":5.0,"bay":76,"tag":"yes"}]},
{"lat":32.684819,"lon":-117.240456,"hd":15.0,"kx":72.5,"ky":24.6,"m":[{"id":1308100734,"ring":[[-58.7,23.1],[16.8,22.5],[16.7,16.9],[19.6,16.9],[19.7,23.1],[47.7,22.9],[47.6,20.2],[62.9,20.1],[62.9,17.1],[71.0,17.1],[70.9,2.6],[70.0,2.6],[69.9,-3.8],[57.9,-3.7],[57.9,-7.0],[55.0,-7.0],[55.0,-8.8],[57.8,-8.8],[57.7,-15.9],[33.1,-15.7],[33.1,-12.7],[18.4,-12.6],[18.4,-13.2],[16.0,-13.2],[16.1,-2.4],[5.2,-2.3],[5.1,-8.2],[6.0,-8.2],[6.0,-11.9],[-7.5,-11.8],[-7.6,-15.2],[-3.5,-15.3],[-3.5,-23.1],[-19.4,-23.0],[-19.4,-19.2],[-25.4,-19.2],[-25.4,-20.8],[-28.9,-20.8],[-28.9,-20.0],[-50.8,-19.9],[-50.9,-20.5],[-54.1,-20.4],[-54.1,-11.5],[-69.3,-11.4],[-69.3,-6.1],[-71.0,-6.1],[-71.0,0.6],[-65.3,0.6],[-65.3,1.2],[-56.0,1.1],[-56.0,2.8],[-57.1,2.8],[-57.1,9.3],[-53.1,9.2],[-53.0,16.9],[-58.8,16.9]],"H":14.0,"bay":91,"tag":"yes"}]},
{"lat":32.68462,"lon":-117.238376,"hd":136.5,"kx":36.0,"ky":20.8,"m":[{"id":1308100738,"ring":[[-34.5,19.3],[34.5,19.3],[34.5,-19.3],[-34.5,-19.3]],"H":12.6,"bay":96,"tag":"yes"}]},
{"lat":32.685834,"lon":-117.236775,"hd":315.7,"kx":45.1,"ky":37.6,"m":[{"id":1174539068,"ring":[[-25.3,1.7],[-25.3,3.3],[-25.3,10.8],[-25.3,19.7],[-30.9,24.7],[-43.6,24.7],[-43.6,28.3],[-43.6,36.1],[10.0,36.1],[9.8,10.9],[2.3,10.9],[2.3,1.7],[-14.6,1.7]],"H":15.1,"bay":81,"tag":"yes"},{"id":1174539067,"ring":[[-14.3,-36.0],[-33.1,-36.1],[-33.3,-5.1],[-25.1,-5.1],[-25.3,1.7],[-14.6,1.7]],"H":8.2,"bay":77,"tag":"yes"},{"id":1174539066,"ring":[[43.2,2.2],[9.7,2.6],[9.8,10.9],[10.0,36.1],[43.6,35.8]],"H":8.4,"bay":76,"tag":"yes"}]},
{"lat":32.686548,"lon":-117.239688,"hd":162.0,"kx":27.2,"ky":14.2,"m":[{"id":1308101002,"ring":[[-16.2,12.7],[25.7,12.7],[25.7,1.8],[-16.2,1.8]],"H":11.3,"bay":72,"tag":"yes"},{"id":1308101003,"ring":[[-24.7,-5.0],[-11.3,-7.8],[-12.3,-12.7],[-25.7,-9.9]],"H":9.1,"bay":71,"tag":"yes"}]},
{"lat":32.684002,"lon":-117.237464,"hd":306.3,"kx":16.6,"ky":14.2,"m":[{"id":1177652657,"ring":[[14.1,-12.5],[-13.6,-12.7],[-15.1,-12.1],[-13.7,12.7],[7.3,12.7],[6.6,-1.3],[15.1,-1.2]],"H":12.9,"bay":105,"tag":"retail"}]},
{"lat":32.686132,"lon":-117.239434,"hd":336.9,"kx":13.3,"ky":6.9,"m":[{"id":1308101001,"ring":[[11.8,5.4],[11.8,-5.4],[-11.8,-5.4],[-11.8,5.4]],"H":10.6,"bay":76,"tag":"yes"}]},
{"lat":32.689859,"lon":-117.245646,"hd":87.2,"kx":12.6,"ky":10.9,"m":[{"id":1308101555,"ring":[[-11.1,9.4],[11.1,9.4],[11.1,-9.4],[-11.1,-9.4]],"H":12.8,"bay":236,"tag":"yes"}]},
{"lat":32.688722,"lon":-117.245835,"hd":176.7,"kx":11.6,"ky":8.6,"m":[{"id":691503872,"ring":[[-9.8,7.1],[10.1,7.1],[9.0,-6.4],[-10.1,-7.1]],"H":10.2,"bay":244,"tag":"yes"}]},
{"lat":32.684402,"lon":-117.239436,"hd":359.3,"kx":23.5,"ky":10.0,"m":[{"id":1308100723,"ring":[[-22.0,8.5],[22.0,8.5],[22.0,-7.1],[9.3,-7.1],[9.3,-8.5],[-8.9,-8.5],[-8.9,-7.0],[-22.0,-7.0]],"H":9.9,"bay":97,"tag":"yes"}]},
{"lat":32.68352,"lon":-117.239759,"hd":136.5,"kx":24.2,"ky":15.3,"m":[{"id":1308100719,"ring":[[-22.7,13.8],[22.3,13.8],[22.3,8.7],[22.7,8.7],[22.7,-1.5],[22.0,-1.6],[22.0,-13.8],[12.0,-13.8],[12.0,-6.2],[-16.6,-6.2],[-16.6,-6.8],[-18.5,-6.8],[-18.5,-6.1],[-20.1,-6.1],[-20.1,-6.6],[-21.9,-6.6],[-21.9,-5.8],[-22.7,-5.8]],"H":9.7,"bay":103,"tag":"yes"}]},
{"lat":32.684072,"lon":-117.240296,"hd":254.4,"kx":16.1,"ky":5.8,"m":[{"id":1308100721,"ring":[[14.6,4.3],[14.6,-2.2],[13.6,-2.2],[13.6,-4.3],[10.9,-4.3],[10.9,-2.1],[-14.6,-2.1],[-14.6,4.3]],"H":8.3,"bay":98,"tag":"yes"}]},
{"lat":32.68664,"lon":-117.237604,"hd":52.6,"kx":21.7,"ky":18.2,"m":[{"id":1308100984,"ring":[[-11.5,-4.2],[19.1,-1.5],[20.2,-13.8],[15.1,-14.2],[15.3,-16.5],[12.0,-16.7],[11.8,-14.6],[-10.4,-16.6]],"H":10.5,"bay":67,"tag":"yes"},{"id":1308100985,"ring":[[-5.4,16.7],[16.8,12.4],[14.4,0.5],[-7.7,4.8]],"H":9.4,"bay":66,"tag":"yes"},{"id":1308100986,"ring":[[-18.5,16.7],[-6.4,14.2],[-8.1,6.3],[-20.2,8.8]],"H":8.9,"bay":68,"tag":"yes"}]},
{"lat":32.684412,"lon":-117.238894,"hd":344.1,"kx":17.8,"ky":9.8,"m":[{"id":1308100736,"ring":[[16.3,-8.3],[5.9,-8.3],[5.9,-5.1],[-16.3,-5.1],[-16.3,5.5],[5.8,5.5],[5.8,8.3],[16.3,8.3]],"H":10.8,"bay":98,"tag":"yes"}]},
{"lat":32.691262,"lon":-117.249857,"hd":347.1,"kx":38.0,"ky":6.5,"m":[{"id":1308101816,"ring":[[-36.5,5.0],[36.5,5.0],[36.5,-5.0],[-36.5,-5.0]],"H":8.8,"bay":193,"tag":"yes"}]},
{"lat":32.690322,"lon":-117.245967,"hd":320.0,"kx":7.8,"ky":7.5,"m":[{"id":1308101565,"ring":[[6.3,-6.0],[-6.3,-6.0],[-6.3,6.0],[6.3,6.0]],"H":8.5,"bay":234,"tag":"yes"}]},
{"lat":32.689885,"lon":-117.24663,"hd":0.1,"kx":10.7,"ky":5.2,"m":[{"id":1308101562,"ring":[[-9.2,3.7],[9.2,3.7],[9.2,-3.7],[-9.2,-3.7]],"H":8.6,"bay":234,"tag":"yes"},{"id":1308101563,"ring":[[-5.3,-4.2],[0.9,-4.2],[0.9,-6.8],[-5.3,-6.8]],"H":5.0,"bay":234,"tag":"yes"}]},
{"lat":32.692611,"lon":-117.25168,"hd":249.9,"kx":7.8,"ky":6.3,"m":[{"id":1308101828,"ring":[[6.3,-4.8],[-6.3,-4.8],[-6.3,4.8],[6.3,4.8]],"H":9.7,"bay":168,"tag":"yes"}]},
{"lat":32.692001,"lon":-117.250105,"hd":346.4,"kx":12.2,"ky":7.7,"m":[{"id":1308101818,"ring":[[10.7,6.2],[10.7,-6.2],[-10.7,-6.2],[-10.7,6.2]],"H":10.1,"bay":188,"tag":"yes"}]},
{"lat":32.692805,"lon":-117.251831,"hd":69.5,"kx":8.0,"ky":5.8,"m":[{"id":1308101829,"ring":[[-6.5,4.3],[6.5,4.3],[6.5,-4.3],[-6.5,-4.3]],"H":8.2,"bay":166,"tag":"yes"}]},
{"lat":32.688443,"lon":-117.24471,"hd":358.3,"kx":11.2,"ky":11.1,"m":[{"id":691503875,"ring":[[9.7,9.6],[9.7,2.2],[-1.1,2.2],[-1.1,-9.6],[-9.7,-9.6],[-9.7,9.6]],"H":8.7,"bay":280,"tag":"government"}]},
{"lat":32.687416,"lon":-117.235915,"hd":244.7,"kx":28.2,"ky":14.7,"m":[{"id":846097447,"ring":[[26.6,-13.2],[-26.7,-13.2],[-26.1,13.2],[26.7,13.2]],"H":14.6,"bay":62,"tag":"yes"}]},
{"lat":32.68638,"lon":-117.223424,"hd":316.1,"kx":82.1,"ky":46.7,"m":[{"id":1281798903,"ring":[[14.2,-45.2],[-7.9,-23.7],[7.2,-8.2],[10.3,-9.3],[11.8,-7.8],[10.4,-3.6],[37.9,24.7],[41.3,23.6],[42.8,25.2],[42.0,28.7],[58.0,45.2],[80.6,23.2],[70.8,13.1],[71.5,12.4],[64.5,5.2],[63.7,6.0],[56.6,-1.4],[57.4,-2.2],[50.4,-9.4],[49.6,-8.7],[42.5,-16.0],[43.3,-16.8],[36.3,-24.0],[35.6,-23.3],[28.5,-30.6],[29.3,-31.4],[22.2,-38.7],[21.4,-37.9]],"H":13.7,"bay":218,"tag":"bunker"},{"id":1281798901,"ring":[[-80.6,34.4],[-63.9,45.2],[-58.7,45.0],[-55.0,42.5],[-43.6,26.3],[-38.1,24.1],[-32.5,20.7],[-15.7,-3.2],[-15.7,-8.7],[-19.6,-15.4],[-15.0,-21.9],[-15.5,-29.3],[-18.2,-33.8],[-33.5,-44.2],[-45.1,-25.0],[-45.9,-25.5],[-55.0,-10.1],[-55.5,-10.5],[-66.0,7.1],[-65.6,7.4],[-70.2,15.3],[-69.5,15.8]],"H":10.9,"bay":206,"tag":"bunker"}]},
{"lat":32.686259,"lon":-117.23358,"hd":230.4,"kx":22.0,"ky":19.0,"m":[{"id":846110175,"ring":[[20.5,11.7],[20.5,0.7],[17.8,0.7],[17.8,-1.3],[15.6,-1.3],[15.6,-5.9],[17.1,-5.9],[17.1,-8.6],[19.6,-8.6],[19.7,-17.4],[3.8,-17.5],[-1.2,-14.7],[-4.0,-10.0],[-4.9,-6.4],[-4.9,-1.8],[-19.9,-1.8],[-20.5,-1.8],[-20.5,7.3],[-13.2,7.3],[-13.2,14.7],[-6.3,14.7],[-6.3,17.5],[10.8,17.5],[10.8,14.4],[11.6,14.4],[12.9,14.4],[12.9,11.7]],"H":10.7,"bay":67,"tag":"yes"}]},
{"lat":32.686795,"lon":-117.236945,"hd":243.8,"kx":16.9,"ky":16.3,"m":[{"id":1308100980,"ring":[[14.3,-14.8],[-5.4,-14.8],[-5.4,-6.3],[-15.4,-6.3],[-15.4,13.9],[-5.2,13.9],[-5.2,14.7],[14.5,14.8],[14.5,0.1],[15.4,0.1],[15.4,-3.8],[14.3,-3.8]],"H":10.1,"bay":64,"tag":"yes"}]},
{"lat":32.689022,"lon":-117.239374,"hd":352.9,"kx":11.3,"ky":8.3,"m":[{"id":1308101523,"ring":[[9.8,6.8],[9.8,-6.8],[-9.8,-6.8],[-9.8,6.8]],"H":12.9,"bay":68,"tag":"yes"}]},
{"lat":32.693792,"lon":-117.240069,"hd":357.7,"kx":18.7,"ky":9.5,"m":[{"id":1308101551,"ring":[[-1.1,8.0],[-1.1,5.7],[1.5,5.7],[1.4,7.8],[4.4,7.8],[4.4,5.8],[9.6,5.7],[9.6,7.5],[14.6,7.5],[14.6,5.5],[17.2,5.5],[17.2,-7.1],[-11.5,-7.1],[-11.5,-8.0],[-13.7,-8.0],[-13.7,-7.0],[-14.0,-7.0],[-14.0,-4.8],[-17.2,-4.8],[-17.2,-3.2],[-14.0,-3.2],[-14.0,2.0],[-17.1,2.0],[-17.1,3.3],[-14.0,3.3],[-14.0,8.0]],"H":8.9,"bay":88,"tag":"yes"}]},
{"lat":32.689118,"lon":-117.238879,"hd":334.0,"kx":16.8,"ky":7.8,"m":[{"id":1308101534,"ring":[[15.3,6.3],[15.3,-6.3],[-15.3,-6.3],[-15.3,6.3]],"H":9.3,"bay":67,"tag":"yes"}]},
{"lat":32.68781,"lon":-117.235419,"hd":64.9,"kx":7.9,"ky":4.9,"m":[{"id":1308100994,"ring":[[6.4,3.4],[6.4,-3.4],[-6.4,-3.4],[-6.4,3.4]],"H":8.3,"bay":62,"tag":"yes"}]},
{"lat":32.689045,"lon":-117.240559,"hd":105.9,"kx":10.8,"ky":9.9,"m":[{"id":1308101022,"ring":[[9.3,8.4],[9.3,-8.4],[-9.0,-8.4],[-9.0,-3.5],[-3.5,-3.5],[-3.5,3.3],[-9.3,3.3],[-9.3,8.4]],"H":11.5,"bay":68,"tag":"yes"}]},
{"lat":32.688935,"lon":-117.24007,"hd":27.1,"kx":29.0,"ky":13.7,"m":[{"id":1308101521,"ring":[[-17.1,8.5],[-10.3,9.8],[-10.7,11.6],[-7.4,12.2],[-7.0,10.2],[-0.5,11.5],[0.4,6.6],[9.9,8.4],[9.5,10.5],[18.4,12.2],[19.8,5.0],[21.5,5.3],[22.0,2.6],[25.1,3.2],[27.5,-9.3],[22.9,-10.2],[23.0,-10.4],[14.0,-12.1],[13.9,-11.6],[11.0,-12.2],[9.9,-6.7],[-7.5,-10.0],[-9.0,-2.6],[-14.8,-3.7],[-15.1,-2.1],[-26.9,-4.4],[-27.5,-1.3],[-15.7,1.0]],"H":12.8,"bay":68,"tag":"yes"}]},
{"lat":32.687243,"lon":-117.236808,"hd":64.4,"kx":10.1,"ky":5.5,"m":[{"id":1308100988,"ring":[[-8.6,4.0],[8.6,4.0],[8.6,-4.0],[-8.6,-4.0]],"H":9.2,"bay":61,"tag":"yes"}]},
{"lat":32.689814,"lon":-117.239344,"hd":2.1,"kx":8.9,"ky":5.4,"m":[{"id":1308101540,"ring":[[7.4,3.9],[7.4,-3.9],[-7.4,-3.9],[-7.4,3.9]],"H":9.8,"bay":70,"tag":"yes"}]},
{"lat":32.687169,"lon":-117.237526,"hd":64.7,"kx":8.0,"ky":5.0,"m":[{"id":1308100993,"ring":[[6.5,3.5],[6.4,-2.8],[6.4,-3.4],[4.7,-3.4],[-6.5,-3.5],[-6.4,3.5]],"H":9.7,"bay":61,"tag":"yes"}]},
{"lat":32.687275,"lon":-117.237261,"hd":64.3,"kx":8.0,"ky":4.9,"m":[{"id":1308100991,"ring":[[6.5,3.4],[6.5,-3.4],[-6.5,-3.4],[-6.5,3.4]],"H":8.1,"bay":60,"tag":"yes"}]},
{"lat":32.695537,"lon":-117.245876,"hd":322.1,"kx":25.2,"ky":15.4,"m":[{"id":1308101861,"ring":[[12.9,-13.9],[-11.5,-13.9],[-14.1,-13.2],[-18.2,-11.1],[-21.2,-8.0],[-22.9,-5.2],[-23.7,-1.7],[-23.7,2.1],[-22.2,6.7],[-20.3,9.6],[-17.6,12.0],[-14.1,13.5],[-11.9,13.9],[12.0,13.9],[16.0,12.5],[19.2,10.4],[21.9,7.2],[23.7,1.4],[23.7,-3.1],[22.5,-6.2],[22.1,-6.8],[20.2,-9.5],[19.9,-10.0],[16.9,-12.5],[15.0,-13.3]],"H":8.6,"bay":99,"tag":"yes"}]},
{"lat":32.688004,"lon":-117.239314,"hd":3.1,"kx":11.5,"ky":9.5,"m":[{"id":1308101011,"ring":[[10.0,6.3],[10.0,-8.0],[-10.0,-8.0],[-10.0,6.2],[3.0,6.2],[3.0,8.0],[8.8,8.0],[8.8,6.3]],"H":12.8,"bay":66,"tag":"yes"}]},
{"lat":32.688523,"lon":-117.238797,"hd":243.6,"kx":26.5,"ky":15.9,"m":[{"id":1308101526,"ring":[[-25.0,-9.0],[-25.0,4.6],[-15.4,4.6],[-15.5,1.0],[-4.4,1.0],[-4.5,-14.4],[-15.6,-14.3],[-15.6,-9.0]],"H":10.2,"bay":66,"tag":"yes"},{"id":1308101524,"ring":[[25.0,1.9],[-5.7,1.9],[-5.7,14.4],[25.0,14.4]],"H":9.9,"bay":66,"tag":"yes"},{"id":1308101525,"ring":[[-3.3,-11.6],[-3.4,0.6],[7.6,0.7],[7.7,-11.5]],"H":5.0,"bay":66,"tag":"yes"},{"id":1308101527,"ring":[[-26.1,13.4],[-21.8,13.5],[-21.7,9.8],[-26.0,9.6]],"H":5.0,"bay":66,"tag":"yes"}]},
{"lat":32.689565,"lon":-117.240411,"hd":15.1,"kx":14.7,"ky":12.7,"m":[{"id":1308101538,"ring":[[-9.7,11.1],[-4.6,11.1],[-4.6,8.5],[-1.9,8.5],[-1.9,2.3],[2.0,2.3],[2.0,8.7],[4.4,8.7],[4.4,11.2],[9.3,11.1],[9.2,8.7],[10.1,8.7],[10.1,2.3],[13.1,2.3],[13.2,-11.2],[4.6,-11.1],[4.6,-9.5],[-4.6,-9.5],[-4.6,-11.1],[-13.2,-11.1],[-13.2,2.4],[-9.7,2.4]],"H":12.7,"bay":70,"tag":"yes"}]},
{"lat":32.688375,"lon":-117.240697,"hd":185.1,"kx":12.8,"ky":11.9,"m":[{"id":1308101016,"ring":[[-9.4,10.4],[9.2,10.4],[9.2,-2.9],[11.3,-2.9],[11.3,-10.4],[4.1,-10.4],[4.1,-3.8],[-4.3,-3.8],[-4.3,-10.4],[-11.3,-10.4],[-11.3,-3.0],[-9.4,-3.0]],"H":11.3,"bay":67,"tag":"yes"}]},
{"lat":32.689518,"lon":-117.239359,"hd":3.1,"kx":8.4,"ky":4.8,"m":[{"id":1308101536,"ring":[[6.9,3.3],[6.9,-3.3],[-6.9,-3.3],[-6.9,3.3]],"H":9.2,"bay":69,"tag":"yes"}]},
{"lat":32.690683,"lon":-117.245587,"hd":344.8,"kx":10.2,"ky":8.8,"m":[{"id":1308101566,"ring":[[0.9,7.3],[0.9,5.1],[8.7,5.1],[8.7,-7.3],[-8.7,-7.3],[-8.7,5.1],[-1.2,5.1],[-1.1,7.3]],"H":9.5,"bay":211,"tag":"yes"},{"id":1308101567,"ring":[[-9.0,-0.5],[-12.6,-0.5],[-12.6,5.0],[-9.0,5.0]],"H":5.0,"bay":216,"tag":"yes"}]},
{"lat":32.693024,"lon":-117.239679,"hd":86.1,"kx":8.8,"ky":7.7,"m":[{"id":1308101549,"ring":[[-7.3,6.2],[2.4,6.2],[2.4,4.0],[7.3,4.0],[7.3,-1.0],[2.4,-1.0],[2.4,-6.2],[-7.3,-6.2]],"H":10.0,"bay":86,"tag":"yes"}]},
{"lat":32.69122,"lon":-117.245924,"hd":179.5,"kx":12.6,"ky":7.8,"m":[{"id":1308101569,"ring":[[-11.1,-6.3],[-11.1,6.3],[8.3,6.3],[8.3,1.7],[11.1,1.7],[11.1,-4.3],[8.3,-4.3],[8.2,-6.2]],"H":12.8,"bay":225,"tag":"yes"}]},
{"lat":32.687712,"lon":-117.239829,"hd":357.7,"kx":19.9,"ky":9.7,"m":[{"id":1308101007,"ring":[[-16.6,3.2],[-16.6,8.2],[18.4,8.2],[18.4,-6.4],[10.1,-6.4],[10.1,-8.2],[-14.5,-8.2],[-14.5,-6.4],[-16.6,-6.4],[-16.6,-5.0],[-18.4,-5.0],[-18.4,3.2]],"H":10.3,"bay":67,"tag":"yes"}]},
{"lat":32.697295,"lon":-117.24754,"hd":283.2,"kx":20.4,"ky":8.5,"m":[{"id":1308101850,"ring":[[-18.9,7.0],[18.7,7.0],[18.7,5.2],[18.1,5.2],[18.1,1.9],[18.9,1.9],[18.9,-7.0],[-18.9,-7.0]],"H":8.8,"bay":90,"tag":"yes"}]},
{"lat":32.691077,"lon":-117.245589,"hd":179.4,"kx":11.2,"ky":8.6,"m":[{"id":1308101568,"ring":[[9.7,-5.4],[1.8,-5.4],[1.8,-7.1],[-0.6,-7.1],[-0.6,-5.6],[-9.7,-5.5],[-9.7,7.1],[9.7,7.1]],"H":8.1,"bay":173,"tag":"yes"}]},
{"lat":32.692934,"lon":-117.251132,"hd":317.2,"kx":11.3,"ky":10.9,"m":[{"id":1308101826,"ring":[[9.8,9.4],[9.8,-9.4],[-8.6,-9.4],[-8.6,-5.0],[-9.8,-5.0],[-9.8,-3.7],[-8.7,-3.7],[-8.7,3.7],[-9.6,3.7],[-9.6,5.0],[-8.7,5.0],[-8.7,9.4]],"H":8.9,"bay":174,"tag":"yes"}]},
{"lat":32.692694,"lon":-117.250318,"hd":342.4,"kx":16.8,"ky":9.1,"m":[{"id":1308101822,"ring":[[15.3,7.6],[15.3,-7.6],[-15.3,-7.6],[-15.3,7.6]],"H":12.9,"bay":184,"tag":"yes"}]},
{"lat":32.696014,"lon":-117.245947,"hd":329.1,"kx":6.9,"ky":4.9,"m":[{"id":1308101862,"ring":[[5.4,3.4],[5.4,-3.4],[-5.4,-3.4],[-5.4,3.4]],"H":9.1,"bay":103,"tag":"yes"}]},
{"lat":32.69757,"lon":-117.249053,"hd":352.8,"kx":13.0,"ky":8.2,"m":[{"id":1308101844,"ring":[[11.5,-6.7],[-11.5,-6.7],[-11.5,6.7],[11.5,6.7]],"H":8.2,"bay":90,"tag":"yes"}]},
{"lat":32.687514,"lon":-117.223503,"hd":272.5,"kx":129.2,"ky":23.5,"m":[{"id":1281798904,"ring":[[127.7,-21.6],[55.8,-22.0],[55.7,-11.1],[-127.5,-12.1],[-127.7,18.7],[-124.8,21.9],[-104.7,22.0],[-101.6,18.1],[-101.5,10.4],[-60.7,10.6],[-57.4,16.0],[-52.0,16.1],[-47.8,21.5],[52.3,22.0],[56.9,17.6],[56.9,7.9],[73.5,8.0],[73.4,13.0],[78.1,16.6],[122.1,16.9],[127.5,12.9]],"H":10.5,"bay":224,"tag":"bunker"}]},
{"lat":32.691568,"lon":-117.225879,"hd":272.7,"kx":32.4,"ky":9.2,"m":[{"id":1281798913,"ring":[[30.9,-7.7],[-30.9,-7.7],[-30.9,7.7],[30.9,7.7]],"H":11.8,"bay":267,"tag":"yes"}]},
{"lat":32.69795,"lon":-117.241196,"hd":310.7,"kx":21.6,"ky":15.8,"m":[{"id":1308102234,"ring":[[20.1,-13.2],[5.7,-13.2],[5.7,-14.3],[-20.1,-14.3],[-20.1,1.3],[-7.6,1.3],[-7.7,8.9],[-13.7,8.9],[-13.7,14.3],[20.1,14.3]],"H":10.1,"bay":100,"tag":"yes"}]},
{"lat":32.698686,"lon":-117.24412,"hd":314.7,"kx":58.9,"ky":18.6,"m":[{"id":1308102236,"ring":[[56.7,9.8],[53.8,8.7],[57.4,-0.3],[20.6,-13.5],[19.6,-10.8],[11.5,-17.1],[7.6,-11.8],[-2.2,-15.4],[-2.3,-15.9],[-6.4,-14.7],[-6.9,-16.8],[-57.4,-2.5],[-54.8,6.6],[-56.4,7.1],[-55.6,9.9],[-53.3,9.2],[-51.0,17.1],[-23.0,9.2],[-24.6,3.6],[-16.6,1.4],[-17.1,-0.6],[-11.5,-2.2],[-14.5,1.5],[-9.5,5.3],[-12.2,8.5],[-10.7,9.2],[-9.6,7.6],[-5.6,9.1],[-6.3,10.9],[-4.9,11.5],[-3.3,7.1],[7.5,11.0],[10.2,3.8],[47.2,17.1],[49.8,10.2],[55.8,12.5]],"H":14.2,"bay":110,"tag":"yes"},{"id":1308102239,"ring":[[57.3,-3.2],[57.9,-6.5],[59.6,-10.0],[56.3,-10.9],[52.8,-12.6],[52.1,-9.2],[50.3,-5.5],[53.7,-4.9]],"H":5.0,"bay":113,"tag":"yes"}]},
{"lat":32.694671,"lon":-117.240184,"hd":171.3,"kx":22.8,"ky":7.8,"m":[{"id":1308101553,"ring":[[-21.3,-6.3],[-21.3,6.3],[21.3,6.3],[21.3,-6.3]],"H":9.1,"bay":90,"tag":"yes"}]},
{"lat":32.688298,"lon":-117.2239,"hd":272.4,"kx":92.6,"ky":15.8,"m":[{"id":1281798905,"ring":[[91.1,-7.7],[87.6,-12.4],[82.6,-14.3],[-79.0,-14.2],[-88.8,-10.4],[-91.1,-6.8],[-91.1,12.7],[15.9,12.7],[15.9,14.0],[24.3,14.1],[24.3,12.7],[30.6,12.7],[30.6,14.1],[39.0,14.1],[39.0,12.7],[45.0,12.7],[45.0,14.2],[53.4,14.2],[53.4,12.7],[59.4,12.7],[59.4,14.2],[67.8,14.2],[67.8,12.7],[73.9,12.7],[73.9,14.3],[82.3,14.3],[82.3,12.7],[91.1,12.6]],"H":8.2,"bay":236,"tag":"bunker"}]},
{"lat":32.701329,"lon":-117.247582,"hd":359.4,"kx":37.4,"ky":30.8,"m":[{"id":1308102272,"ring":[[-10.2,16.4],[-10.2,17.9],[-35.7,18.0],[-35.6,28.4],[-10.2,28.4],[-10.2,29.3],[7.9,29.3],[7.9,28.4],[33.1,28.3],[33.1,25.4],[35.9,25.4],[35.9,17.6],[7.9,17.7],[7.9,16.9],[-7.3,16.9],[-7.3,16.4]],"H":11.4,"bay":90,"tag":"yes"},{"id":1308102273,"ring":[[33.2,-5.9],[8.0,-5.9],[8.0,-6.7],[-10.2,-6.7],[-10.2,-5.8],[-35.9,-5.8],[-35.9,4.8],[-10.2,4.8],[-10.2,5.5],[4.8,5.5],[4.8,6.4],[7.9,6.4],[7.9,4.7],[33.1,4.8]],"H":9.1,"bay":90,"tag":"yes"},{"id":1308102274,"ring":[[-35.9,-29.3],[-35.9,-18.9],[-32.8,-18.9],[-32.8,-16.8],[-28.2,-16.8],[-28.2,-18.9],[-9.7,-18.9],[-9.7,-29.3]],"H":8.1,"bay":90,"tag":"yes"}]},
{"lat":32.700365,"lon":-117.247061,"hd":359.5,"kx":14.9,"ky":6.8,"m":[{"id":1308102258,"ring":[[12.8,5.3],[12.8,0.8],[13.3,0.8],[13.4,-0.7],[12.8,-0.7],[12.9,-5.3],[-13.3,-5.3],[-13.4,5.3]],"H":12.0,"bay":90,"tag":"yes"}]},
{"lat":32.699523,"lon":-117.24823,"hd":359.4,"kx":25.4,"ky":15.8,"m":[{"id":1308102251,"ring":[[11.0,14.3],[14.8,13.3],[18.4,11.0],[21.0,8.7],[22.6,6.1],[23.4,3.8],[23.9,1.8],[23.9,-1.5],[23.5,-3.8],[22.4,-6.7],[19.8,-10.1],[17.5,-12.0],[15.0,-13.3],[11.9,-14.3],[-11.7,-14.3],[-15.2,-13.1],[-18.1,-11.5],[-19.3,-10.5],[-21.4,-8.3],[-23.0,-5.5],[-23.9,-2.5],[-23.9,2.4],[-23.4,3.8],[-22.8,5.5],[-22.2,6.8],[-20.9,8.8],[-18.4,11.2],[-15.2,13.2],[-11.3,14.3]],"H":8.4,"bay":90,"tag":"yes"}]},
{"lat":32.699569,"lon":-117.247053,"hd":179.0,"kx":14.6,"ky":6.8,"m":[{"id":1308102253,"ring":[[13.1,-5.3],[-2.1,-5.3],[-2.1,-4.5],[-4.5,-4.5],[-4.5,-5.2],[-13.1,-5.2],[-13.1,0.2],[-12.3,0.2],[-12.3,4.8],[8.6,4.8],[8.6,5.3],[13.1,5.3]],"H":8.8,"bay":90,"tag":"yes"}]},
{"lat":32.697614,"lon":-117.246371,"hd":162.5,"kx":16.8,"ky":5.2,"m":[{"id":1308101859,"ring":[[15.3,3.7],[15.3,-2.8],[12.1,-2.8],[12.1,-3.7],[10.9,-3.7],[11.0,-2.7],[-14.2,-2.7],[-14.2,0.0],[-15.3,0.0],[-15.3,1.2],[-14.2,1.2],[-14.2,3.7]],"H":9.7,"bay":103,"tag":"yes"}]},
{"lat":32.699995,"lon":-117.247575,"hd":179.5,"kx":55.0,"ky":8.0,"m":[{"id":1308102256,"ring":[[-15.2,6.5],[15.1,6.4],[15.1,2.2],[15.1,-3.9],[14.2,-3.9],[9.5,-3.9],[9.5,-5.1],[7.4,-5.1],[7.4,-3.8],[1.2,-3.8],[1.2,-6.5],[-5.7,-6.5],[-7.4,-6.5],[-7.4,-5.1],[-9.9,-5.1],[-9.9,-4.1],[-14.2,-4.1],[-15.2,-4.1]],"H":10.9,"bay":90,"tag":"yes"},{"id":1308102252,"ring":[[53.5,-3.9],[27.3,-4.0],[27.3,0.3],[26.9,0.3],[26.9,2.0],[27.3,2.0],[27.3,6.5],[53.5,6.5]],"H":9.9,"bay":90,"tag":"yes"},{"id":1308102260,"ring":[[-27.3,-3.9],[-30.9,-3.9],[-30.9,-6.1],[-35.8,-6.1],[-35.8,-3.9],[-53.5,-4.0],[-53.5,6.5],[-27.3,6.5],[-27.3,4.5],[-25.8,4.5],[-25.8,2.7],[-27.3,2.7]],"H":12.0,"bay":90,"tag":"yes"}]},
{"lat":32.69811,"lon":-117.248098,"hd":330.6,"kx":52.5,"ky":22.7,"m":[{"id":1308101851,"ring":[[6.5,-13.0],[-16.2,-4.2],[-22.8,-21.2],[-29.6,-18.6],[-30.0,-19.9],[-32.4,-19.0],[-33.0,-20.5],[-37.5,-18.7],[-35.9,-14.6],[-34.0,-15.3],[-27.9,0.4],[-51.0,9.3],[-49.1,14.2],[-50.5,14.8],[-49.6,17.0],[-48.2,16.5],[-46.4,21.2],[11.1,-1.1],[9.2,-5.9],[10.3,-6.3],[9.4,-8.6],[8.3,-8.1]],"H":10.7,"bay":90,"tag":"yes"},{"id":1308101854,"ring":[[45.9,-2.4],[18.5,8.1],[23.5,21.2],[51.0,10.7]],"H":9.2,"bay":90,"tag":"yes"}]},
{"lat":32.698695,"lon":-117.247466,"hd":337.8,"kx":21.1,"ky":8.0,"m":[{"id":1308101858,"ring":[[14.0,-6.5],[-16.6,-6.5],[-16.6,-6.3],[-19.3,-6.3],[-19.3,-0.6],[-19.6,-0.6],[-19.6,6.5],[19.6,6.5],[19.6,-2.5],[14.0,-2.5]],"H":11.7,"bay":90,"tag":"yes"}]},
{"lat":32.700739,"lon":-117.247695,"hd":269.4,"kx":18.6,"ky":14.8,"m":[{"id":1308102268,"ring":[[-17.1,12.9],[-12.5,12.9],[-12.5,13.3],[-11.2,13.3],[-11.2,12.9],[-6.7,12.9],[-6.7,-0.7],[-4.7,-0.7],[-4.7,-5.3],[-4.1,-5.3],[-4.1,-9.5],[-6.6,-9.5],[-6.6,-13.3],[-17.1,-13.3]],"H":9.5,"bay":90,"tag":"yes"},{"id":1308102267,"ring":[[17.0,12.6],[17.1,-13.3],[6.5,-13.3],[6.5,12.8],[11.1,12.8],[11.1,13.3],[12.8,13.3],[12.8,12.6]],"H":9.8,"bay":90,"tag":"yes"}]},
{"lat":32.698763,"lon":-117.246796,"hd":331.7,"kx":14.1,"ky":6.0,"m":[{"id":1308102244,"ring":[[12.6,-4.5],[-12.6,-4.5],[-12.6,4.5],[12.6,4.5]],"H":9.0,"bay":90,"tag":"yes"}]},
{"lat":32.700356,"lon":-117.247313,"hd":179.4,"kx":15.4,"ky":6.7,"m":[{"id":1308102259,"ring":[[12.5,-5.2],[-13.6,-5.2],[-13.6,-0.8],[-13.9,-0.8],[-13.9,0.7],[-13.5,0.7],[-13.5,5.2],[12.4,5.2],[12.4,-0.6],[13.9,-0.6],[13.9,-2.5],[12.5,-2.5]],"H":12.5,"bay":90,"tag":"yes"}]},
{"lat":32.701313,"lon":-117.24945,"hd":244.6,"kx":17.1,"ky":11.4,"m":[{"id":1308102480,"ring":[[15.6,9.9],[15.6,-9.9],[-15.6,-9.9],[-15.6,9.9]],"H":9.9,"bay":90,"tag":"yes"}]},
{"lat":32.696687,"lon":-117.244269,"hd":161.4,"kx":15.6,"ky":14.6,"m":[{"id":1308102232,"ring":[[-0.1,8.2],[14.1,8.2],[14.1,-13.1],[-0.0,-13.1]],"H":11.6,"bay":100,"tag":"yes"},{"id":1308102233,"ring":[[-14.1,-8.2],[-14.1,13.1],[-3.1,13.1],[-3.1,-8.3]],"H":8.7,"bay":101,"tag":"yes"}]},
{"lat":32.693852,"lon":-117.238632,"hd":12.5,"kx":9.2,"ky":4.6,"m":[{"id":1174558192,"ring":[[7.7,3.1],[7.7,-3.1],[-7.7,-3.1],[-7.7,3.1]],"H":9.7,"bay":88,"tag":"yes"}]},
{"lat":32.699991,"lon":-117.247058,"hd":359.4,"kx":15.9,"ky":6.9,"m":[{"id":1308102255,"ring":[[-14.4,-1.5],[-13.5,-1.5],[-13.5,0.8],[-14.4,0.8],[-14.4,5.4],[11.7,5.4],[11.7,2.9],[14.4,2.9],[14.4,-2.6],[11.7,-2.6],[11.8,-5.4],[-14.4,-5.4]],"H":9.2,"bay":90,"tag":"yes"}]},
{"lat":32.701903,"lon":-117.250111,"hd":61.0,"kx":17.3,"ky":11.3,"m":[{"id":1308102483,"ring":[[15.7,8.9],[15.8,-7.6],[4.3,-7.6],[4.3,-9.8],[-3.8,-9.8],[-3.8,-7.9],[-15.8,-7.9],[-15.8,8.9],[-13.1,8.9],[-13.1,9.8],[-10.3,9.8],[-10.3,8.9]],"H":11.4,"bay":90,"tag":"yes"}]},
{"lat":32.698383,"lon":-117.249238,"hd":81.9,"kx":20.1,"ky":16.1,"m":[{"id":1308101856,"ring":[[18.6,14.6],[18.6,-14.6],[4.6,-14.6],[4.6,0.6],[2.9,0.6],[2.9,-4.1],[-18.6,-4.1],[-18.6,10.1],[2.9,10.1],[2.9,5.4],[4.7,5.4],[4.7,14.6]],"H":9.8,"bay":90,"tag":"yes"}]},
{"lat":32.700711,"lon":-117.248778,"hd":330.7,"kx":16.7,"ky":7.5,"m":[{"id":1308102465,"ring":[[15.2,-6.0],[-15.2,-6.0],[-15.2,6.0],[15.2,6.0]],"H":10.1,"bay":90,"tag":"yes"}]},
{"lat":32.698986,"lon":-117.247201,"hd":331.6,"kx":16.5,"ky":8.3,"m":[{"id":1308102247,"ring":[[3.1,-4.5],[-15.0,-4.5],[-15.0,4.4],[2.9,4.5],[2.9,6.8],[15.0,6.8],[15.0,-6.8],[3.1,-6.8]],"H":9.7,"bay":90,"tag":"yes"}]},
{"lat":32.702721,"lon":-117.237303,"hd":208.0,"kx":38.0,"ky":16.3,"m":[{"id":1308116523,"ring":[[36.4,14.8],[36.5,2.3],[14.9,2.0],[14.8,5.9],[11.2,5.8],[11.2,1.3],[-11.3,1.0],[-11.4,12.5],[-9.3,12.6],[-9.4,14.1]],"H":9.2,"bay":107,"tag":"yes"},{"id":1308116524,"ring":[[-36.5,14.8],[-21.6,14.8],[-21.6,6.6],[-21.9,6.5],[-21.9,-1.8],[-23.5,-1.8],[-23.5,-3.6],[-24.0,-3.6],[-24.0,-10.0],[-23.5,-10.0],[-23.5,-14.8],[-33.2,-14.8],[-33.2,-10.0],[-34.3,-10.0],[-34.3,-4.8],[-35.7,-4.8],[-35.7,6.4],[-36.5,6.4]],"H":9.4,"bay":106,"tag":"yes"}]},
{"lat":32.702875,"lon":-117.237984,"hd":296.9,"kx":43.9,"ky":26.1,"m":[{"id":1308116526,"ring":[[-41.3,24.6],[4.7,24.6],[4.7,-6.1],[-41.3,-6.1],[-41.3,7.7],[-42.4,7.7],[-42.4,11.0],[-41.3,11.0]],"H":15.6,"bay":107,"tag":"yes"},{"id":1308116528,"ring":[[42.4,-18.5],[31.2,-21.4],[30.4,-18.5],[28.1,-19.1],[27.6,-17.1],[25.6,-17.6],[26.0,-19.0],[24.6,-19.4],[23.9,-16.4],[27.0,-15.6],[26.2,-12.5],[37.5,-9.6],[39.9,-9.9],[40.4,-12.1],[40.7,-12.0]],"H":9.5,"bay":105,"tag":"yes"},{"id":1308116525,"ring":[[22.5,-11.3],[20.7,-18.9],[19.7,-23.3],[15.2,-23.2],[15.2,-23.8],[10.2,-23.7],[10.2,-24.6],[8.7,-24.6],[8.7,-23.8],[-2.7,-23.7],[-2.7,-24.5],[-6.5,-24.4],[-6.5,-23.7],[-18.0,-23.6],[-18.0,-24.4],[-21.9,-24.3],[-21.9,-23.4],[-37.1,-23.3],[-37.0,-10.9],[-35.0,-10.9],[-35.0,-9.5],[-29.5,-9.5],[-29.5,-10.9]],"H":12.9,"bay":106,"tag":"yes"},{"id":1308116527,"ring":[[43.7,26.4],[43.6,8.5],[18.1,8.7],[18.1,14.1],[12.9,14.1],[13.0,26.6]],"H":5.0,"bay":106,"tag":"yes"}]},
{"lat":32.700166,"lon":-117.239441,"hd":207.0,"kx":18.9,"ky":14.1,"m":[{"id":1308116501,"ring":[[16.5,-4.5],[14.0,-4.5],[14.0,-4.0],[12.2,-4.0],[12.2,-6.0],[8.6,-6.0],[8.6,-10.0],[-9.1,-10.0],[-9.1,-12.6],[-17.4,-12.6],[-17.4,12.6],[17.4,12.6],[17.4,9.1],[13.7,9.1],[13.7,6.8],[12.7,6.8],[12.7,5.2],[16.5,5.2]],"H":11.6,"bay":108,"tag":"yes"}]},
{"lat":32.692259,"lon":-117.225841,"hd":92.7,"kx":32.4,"ky":9.4,"m":[{"id":1281798916,"ring":[[-30.9,7.9],[30.9,7.9],[30.9,-7.9],[-30.9,-7.9]],"H":9.0,"bay":268,"tag":"yes"}]},
{"lat":32.701261,"lon":-117.239019,"hd":207.0,"kx":32.4,"ky":19.4,"m":[{"id":1308116508,"ring":[[30.9,1.9],[-30.9,1.9],[-30.9,17.9],[30.9,17.9]],"H":8.6,"bay":109,"tag":"yes"},{"id":1308116509,"ring":[[-30.8,-17.9],[-30.9,-10.2],[30.6,-9.9],[30.6,-17.5]],"H":11.1,"bay":109,"tag":"yes"}]},
{"lat":32.698138,"lon":-117.238512,"hd":359.3,"kx":8.9,"ky":6.2,"m":[{"id":1174558200,"ring":[[-7.4,-4.7],[-7.4,4.7],[7.3,4.7],[7.4,-4.6]],"H":8.5,"bay":101,"tag":"yes"}]},
{"lat":32.702992,"lon":-117.238777,"hd":27.1,"kx":25.1,"ky":19.1,"m":[{"id":1308116530,"ring":[[23.0,17.6],[22.9,-13.3],[23.6,-13.3],[23.6,-17.6],[11.5,-17.6],[11.5,-13.2],[-13.9,-13.2],[-13.9,5.1],[-17.0,5.1],[-17.0,9.4],[-13.9,9.4],[-13.9,10.7],[-23.6,10.7],[-23.5,14.8],[-16.9,17.6]],"H":15.1,"bay":105,"tag":"yes"}]},
{"lat":32.702207,"lon":-117.238181,"hd":207.2,"kx":37.4,"ky":19.9,"m":[{"id":1308116520,"ring":[[-35.9,-18.4],[-35.9,18.4],[-11.2,18.4],[-11.2,17.3],[2.5,17.3],[2.5,-12.7],[-11.1,-12.7],[-11.1,-18.4]],"H":12.4,"bay":107,"tag":"yes"},{"id":1308116519,"ring":[[9.7,-12.6],[9.5,17.5],[35.8,17.7],[35.9,-12.4]],"H":10.5,"bay":109,"tag":"yes"}]},
{"lat":32.702253,"lon":-117.23882,"hd":117.0,"kx":29.8,"ky":14.6,"m":[{"id":1308116518,"ring":[[28.3,13.1],[28.3,-13.1],[-16.3,-13.1],[-16.3,-9.3],[-28.3,-9.3],[-28.3,8.0],[-16.2,8.0],[-16.2,13.1]],"H":15.6,"bay":108,"tag":"yes"}]},
{"lat":32.701148,"lon":-117.247068,"hd":359.4,"kx":16.8,"ky":6.9,"m":[{"id":1308102275,"ring":[[-15.3,5.4],[15.3,5.4],[15.3,-5.4],[-15.3,-5.4]],"H":10.7,"bay":90,"tag":"yes"}]},
{"lat":32.701689,"lon":-117.246861,"hd":179.5,"kx":36.6,"ky":5.9,"m":[{"id":1308102475,"ring":[[-35.1,-4.4],[-35.1,4.4],[-5.6,4.4],[-5.6,-4.4]],"H":10.2,"bay":90,"tag":"yes"},{"id":1308102278,"ring":[[35.1,-4.3],[5.6,-4.3],[5.6,4.4],[35.1,4.4]],"H":8.9,"bay":90,"tag":"yes"}]},
{"lat":32.705868,"lon":-117.247853,"hd":90.0,"kx":37.0,"ky":8.2,"m":[{"id":1308102502,"ring":[[-0.8,6.7],[-0.8,-6.7],[-35.5,-6.7],[-35.5,6.7]],"H":12.6,"bay":90,"tag":"yes"},{"id":1308102503,"ring":[[0.4,2.3],[35.5,2.4],[35.5,-5.0],[0.5,-5.2]],"H":9.8,"bay":90,"tag":"yes"}]},
{"lat":32.70641,"lon":-117.247577,"hd":271.3,"kx":28.3,"ky":21.5,"m":[{"id":1308102507,"ring":[[-26.8,-20.0],[-26.8,20.0],[23.8,20.0],[23.8,15.0],[26.8,15.0],[26.8,10.4],[24.0,10.4],[24.0,-20.0],[19.6,-20.0],[17.7,-20.0],[7.5,-20.0],[5.1,-20.0],[-5.4,-20.0],[-7.6,-20.0]],"H":13.8,"bay":90,"tag":"yes"}]},
{"lat":32.701575,"lon":-117.239853,"hd":12.9,"kx":20.6,"ky":13.3,"m":[{"id":1308116497,"ring":[[18.1,11.8],[18.1,6.7],[19.0,6.7],[19.1,3.9],[18.2,3.9],[18.2,-4.5],[19.1,-4.5],[19.1,-7.0],[18.3,-7.0],[18.3,-11.7],[8.9,-11.7],[8.9,-10.2],[3.0,-10.2],[3.0,-11.8],[-3.3,-11.8],[-3.3,-10.3],[-9.2,-10.3],[-9.2,-11.7],[-18.3,-11.7],[-18.3,-7.0],[-19.1,-7.0],[-19.1,-4.6],[-18.4,-4.6],[-18.4,3.8],[-19.0,3.8],[-19.1,6.5],[-18.3,6.5],[-18.3,11.8]],"H":10.3,"bay":108,"tag":"yes"}]},
{"lat":32.703794,"lon":-117.247994,"hd":332.5,"kx":24.1,"ky":8.2,"m":[{"id":1308102487,"ring":[[22.6,6.7],[22.6,0.5],[20.3,0.5],[20.3,-1.2],[18.3,-1.2],[18.3,-6.7],[1.2,-6.7],[1.2,-6.2],[-5.7,-6.2],[-5.7,-6.6],[-22.6,-6.6],[-22.6,6.7]],"H":10.6,"bay":90,"tag":"yes"}]},
{"lat":32.70061,"lon":-117.239067,"hd":27.2,"kx":8.4,"ky":5.3,"m":[{"id":1308116506,"ring":[[-6.9,3.8],[6.9,3.8],[6.9,-3.8],[-5.7,-3.8],[-5.6,-0.8],[-6.9,-0.8]],"H":9.3,"bay":109,"tag":"yes"}]},
{"lat":32.702974,"lon":-117.248602,"hd":3.3,"kx":35.0,"ky":18.2,"m":[{"id":1308102478,"ring":[[8.5,-4.0],[8.5,-7.9],[7.7,-7.9],[7.7,-10.7],[-9.5,-11.0],[-9.5,-13.5],[-22.2,-13.7],[-22.2,-16.6],[-30.3,-16.7],[-30.5,-4.6],[-9.4,-4.3],[-9.4,-5.2],[-8.0,-5.2],[-8.0,-4.3]],"H":10.8,"bay":90,"tag":"yes"},{"id":1308102477,"ring":[[33.5,16.7],[33.5,3.7],[27.1,3.7],[27.1,13.0],[4.3,13.0],[4.3,-0.9],[-4.0,-0.9],[-4.0,8.6],[-5.1,8.6],[-5.1,12.7],[-27.0,12.7],[-27.0,3.3],[-33.5,3.3],[-33.5,16.7]],"H":12.0,"bay":90,"tag":"yes"}]},
{"lat":32.704452,"lon":-117.248309,"hd":24.4,"kx":29.2,"ky":16.5,"m":[{"id":1308102492,"ring":[[27.7,15.0],[27.2,2.3],[27.4,-12.3],[22.2,-12.4],[15.0,-15.0],[12.6,-12.2],[11.8,-12.2],[11.7,-14.2],[10.9,-14.6],[-27.7,7.1],[-23.5,14.6],[-2.7,14.6],[9.0,8.0],[13.0,15.0]],"H":11.7,"bay":90,"tag":"yes"},{"id":1308102491,"ring":[[-20.5,-8.1],[-10.1,-14.0],[-12.4,-18.2],[-22.9,-12.3]],"H":5.0,"bay":90,"tag":"yes"}]},
{"lat":32.70171,"lon":-117.237836,"hd":50.6,"kx":17.1,"ky":9.4,"m":[{"id":1308116516,"ring":[[-6.8,7.9],[6.3,7.9],[6.3,6.1],[15.6,6.1],[15.6,-5.7],[6.3,-5.7],[6.3,-7.9],[-6.6,-7.9],[-6.6,-6.1],[-15.6,-6.0],[-15.6,6.0],[-6.8,6.0]],"H":10.8,"bay":110,"tag":"yes"}]},
{"lat":32.698457,"lon":-117.240085,"hd":186.0,"kx":9.0,"ky":6.1,"m":[{"id":1308102235,"ring":[[-5.7,4.6],[7.5,4.6],[7.5,-4.6],[-5.7,-4.6],[-5.7,-3.2],[-6.3,-3.2],[-6.3,-2.1],[-5.7,-2.1],[-5.7,-1.0],[-7.5,-1.0],[-7.5,3.4],[-5.7,3.4]],"H":8.9,"bay":102,"tag":"yes"}]},
{"lat":32.701511,"lon":-117.247325,"hd":359.3,"kx":14.5,"ky":6.8,"m":[{"id":1308102276,"ring":[[13.0,5.3],[13.0,-5.3],[-13.0,-5.3],[-13.0,5.3]],"H":10.9,"bay":90,"tag":"yes"}]},
{"lat":32.702282,"lon":-117.248235,"hd":89.8,"kx":13.9,"ky":11.1,"m":[{"id":1308102476,"ring":[[-12.4,9.6],[12.4,9.6],[12.4,-8.5],[-3.5,-8.5],[-3.5,-9.6],[-12.4,-9.6]],"H":10.3,"bay":90,"tag":"yes"}]},
{"lat":32.702449,"lon":-117.239805,"hd":47.0,"kx":9.8,"ky":9.8,"m":[{"id":1020669083,"ring":[[6.5,-5.3],[4.3,-7.2],[1.6,-8.2],[-1.3,-8.3],[-3.8,-7.5],[-6.0,-5.9],[-7.5,-3.8],[-8.3,-1.3],[-8.3,1.3],[-7.5,3.8],[-6.0,5.9],[-3.8,7.5],[-1.3,8.3],[1.3,8.3],[4.1,7.3],[6.3,5.5],[7.8,3.0],[8.3,0.1],[7.9,-2.7]],"H":9.6,"bay":107,"tag":"yes"}]},
{"lat":32.704835,"lon":-117.248125,"hd":294.4,"kx":13.6,"ky":7.7,"m":[{"id":1308102493,"ring":[[12.1,-6.2],[-12.1,-6.2],[-12.1,6.2],[12.1,6.2]],"H":8.7,"bay":90,"tag":"yes"}]},
{"lat":32.705473,"lon":-117.249264,"hd":81.6,"kx":21.4,"ky":8.0,"m":[{"id":416211395,"ring":[[-19.9,-6.5],[-19.9,6.5],[19.9,6.5],[19.9,-6.5]],"H":10.1,"bay":90,"tag":"yes"}]},
{"lat":32.701872,"lon":-117.248316,"hd":359.7,"kx":16.3,"ky":5.8,"m":[{"id":1308102469,"ring":[[14.8,-4.3],[-14.8,-4.3],[-14.8,4.3],[14.8,4.3]],"H":12.5,"bay":90,"tag":"yes"}]},
{"lat":32.699384,"lon":-117.224889,"hd":24.2,"kx":44.5,"ky":17.0,"m":[{"id":1281800954,"ring":[[43.0,15.5],[43.0,-15.5],[-43.0,-15.5],[-43.0,15.5]],"H":11.8,"bay":286,"tag":"yes"}]},
{"lat":32.697286,"lon":-117.22275,"hd":33.6,"kx":24.5,"ky":18.6,"m":[{"id":1281800930,"ring":[[-23.0,17.0],[-20.6,17.1],[-20.5,15.7],[22.0,17.1],[23.0,-13.6],[7.9,-14.1],[8.0,-17.0],[5.8,-17.1],[5.8,-15.8],[1.7,-15.9],[1.7,-14.2],[-19.7,-14.9],[-19.7,-16.2],[-21.9,-16.3]],"H":11.9,"bay":283,"tag":"yes"}]},
{"lat":32.704924,"lon":-117.236741,"hd":164.6,"kx":20.7,"ky":19.3,"m":[{"id":1308116940,"ring":[[-19.2,-17.8],[-19.2,15.3],[0.7,15.3],[0.7,17.8],[19.2,17.8],[19.2,2.1],[4.2,2.1],[4.2,0.8],[1.0,0.8],[1.0,2.1],[0.5,2.1],[0.5,2.8],[-7.3,2.9],[-7.3,1.2],[-6.7,1.2],[-6.7,-17.8]],"H":10.3,"bay":95,"tag":"yes"}]},
{"lat":32.7045,"lon":-117.236514,"hd":178.6,"kx":19.2,"ky":6.8,"m":[{"id":1308116933,"ring":[[-16.6,-5.3],[-16.6,-2.2],[-17.7,-2.2],[-17.7,1.4],[-16.5,1.4],[-16.5,3.3],[-4.5,3.3],[-4.5,5.3],[17.7,5.3],[17.7,-5.3]],"H":12.3,"bay":98,"tag":"yes"}]},
{"lat":32.704785,"lon":-117.238133,"hd":89.8,"kx":49.8,"ky":43.7,"m":[{"id":1308116941,"ring":[[15.8,-42.2],[14.9,-41.8],[14.3,-41.3],[14.0,-40.6],[13.4,-15.1],[5.4,-15.3],[4.8,-15.0],[4.1,-14.4],[3.7,-13.7],[3.0,12.8],[3.3,13.5],[4.2,14.2],[4.8,14.4],[12.6,14.6],[11.9,39.9],[12.2,40.7],[12.7,41.4],[13.4,41.7],[35.0,42.2],[35.9,42.0],[36.7,41.4],[37.2,40.4],[37.9,15.0],[45.9,15.2],[46.7,14.8],[47.3,14.1],[47.6,13.3],[48.3,-13.0],[48.0,-13.6],[47.6,-14.2],[46.9,-14.5],[38.7,-14.7],[39.4,-40.1],[39.0,-40.8],[38.5,-41.4],[37.8,-41.6]],"H":11.9,"bay":98,"tag":"yes"},{"id":1308116942,"ring":[[-29.7,42.2],[-29.4,30.8],[-27.7,30.9],[-27.2,11.8],[-22.4,11.9],[-22.7,23.7],[-24.1,23.7],[-24.3,28.6],[-22.7,28.7],[-22.9,36.5],[-13.2,36.8],[-13.2,38.0],[-12.7,38.0],[-12.8,38.7],[-8.1,38.8],[-7.2,5.1],[-9.0,5.1],[-8.5,-10.7],[-13.4,-10.8],[-13.4,-12.4],[-16.8,-12.5],[-16.8,-10.9],[-21.8,-11.1],[-21.9,-10.4],[-23.7,-10.5],[-23.8,-6.1],[-22.0,-6.1],[-22.2,1.6],[-26.9,1.5],[-26.5,-13.3],[-24.9,-13.3],[-24.8,-16.2],[-26.5,-16.3],[-26.4,-18.2],[-28.2,-18.2],[-27.8,-29.6],[-37.6,-29.9],[-37.7,-25.1],[-42.5,-25.2],[-42.7,-18.7],[-47.1,-18.8],[-47.1,-17.1],[-48.0,-17.1],[-48.1,-13.9],[-47.1,-13.9],[-47.3,-8.7],[-39.8,-8.5],[-39.9,-4.7],[-38.3,-4.7],[-38.9,17.0],[-40.3,17.0],[-40.4,20.6],[-48.0,20.4],[-48.3,30.5],[-39.2,30.7],[-39.5,42.0]],"H":12.7,"bay":98,"tag":"yes"}]},
{"lat":32.707747,"lon":-117.246975,"hd":12.3,"kx":99.1,"ky":41.1,"m":[{"id":526024842,"ring":[[95.3,39.3],[94.8,-18.6],[97.5,-18.6],[97.6,-36.5],[-24.1,-36.9],[-24.1,-39.6],[-27.6,-38.3],[-28.1,-36.0],[-97.6,-36.2],[-96.7,39.6],[-80.6,39.5],[-80.7,-13.4],[-79.2,-13.3],[-79.2,-19.7],[-68.6,-19.5],[-66.6,38.8],[-51.5,38.9],[-51.2,-18.5],[-38.7,-18.2],[-36.8,39.2],[-22.2,39.4],[-22.6,-18.7],[-9.4,-18.7],[-8.2,39.0],[7.5,39.5],[7.5,-19.1],[20.5,-19.4],[20.5,39.0],[37.4,39.6],[37.1,-18.5],[68.2,-18.0],[68.0,-15.9],[53.1,-16.2],[52.1,39.0]],"H":12.4,"bay":90,"tag":"yes"}]},
{"lat":32.703848,"lon":-117.238282,"hd":90.0,"kx":52.0,"ky":41.9,"m":[{"id":1308116918,"ring":[[50.5,-17.2],[37.8,-17.6],[36.9,10.5],[32.3,10.3],[31.9,21.6],[36.6,21.7],[36.6,22.0],[49.3,22.4]],"H":10.6,"bay":102,"tag":"yes"},{"id":1308116917,"ring":[[18.9,34.7],[19.5,17.8],[21.0,17.9],[21.1,15.1],[19.6,15.1],[19.6,14.1],[23.4,14.3],[24.0,-0.8],[20.1,-1.0],[20.2,-5.2],[15.7,-5.4],[15.9,-9.0],[11.5,-9.2],[11.4,-5.6],[-4.2,-6.2],[-4.2,-5.3],[-5.6,-5.3],[-6.2,9.2],[-16.9,8.8],[-17.1,13.0],[-19.9,12.9],[-19.9,11.7],[-23.1,11.6],[-22.7,0.6],[-20.0,0.7],[-20.1,3.0],[-16.9,3.1],[-16.8,0.9],[-9.9,1.1],[-9.3,-15.3],[-18.8,-15.6],[-19.0,-8.9],[-38.3,-9.6],[-38.3,-11.6],[-39.8,-11.7],[-39.6,-16.7],[-48.6,-17.0],[-48.9,-8.4],[-50.4,-8.5],[-50.5,-6.1],[-49.1,-6.0],[-49.3,-0.0],[-35.9,0.5],[-36.1,3.7],[-34.2,3.8],[-35.0,26.0],[-36.7,26.0],[-36.9,29.8],[-50.2,29.3],[-50.5,38.9],[-11.0,40.4],[-10.6,30.5],[-17.8,30.3],[-17.7,26.8],[-22.5,26.7],[-22.6,30.0],[-23.6,30.0],[-23.1,18.0],[-22.4,18.0],[-22.6,23.1],[-16.2,23.4],[-16.2,24.5],[-10.1,24.7],[-10.0,22.4],[-5.8,22.5],[-6.2,34.3],[-0.9,34.5],[-1.0,35.8],[2.2,35.9],[2.3,34.6],[6.8,34.8],[6.9,34.3],[11.3,34.5],[11.2,36.0],[14.3,36.1],[14.4,34.6]],"H":13.1,"bay":102,"tag":"yes"},{"id":1308116532,"ring":[[-12.9,-26.0],[9.1,-25.4],[9.1,-24.2],[12.1,-24.1],[12.1,-25.2],[26.5,-24.8],[26.8,-37.7],[23.6,-37.8],[23.7,-39.6],[17.5,-39.7],[17.5,-38.0],[13.2,-38.1],[13.2,-39.0],[9.5,-39.1],[9.5,-38.3],[6.1,-38.4],[6.2,-40.2],[1.7,-40.4],[1.6,-38.5],[-3.7,-38.6],[-3.7,-39.9],[-6.2,-40.0],[-6.2,-38.7],[-8.2,-38.8],[-8.2,-40.1],[-11.1,-40.2],[-11.2,-38.8],[-12.5,-38.8]],"H":10.2,"bay":104,"tag":"yes"},{"id":1308116533,"ring":[[-57.5,-25.3],[-38.2,-29.6],[-38.0,-28.5],[-34.9,-29.2],[-35.2,-30.3],[-18.7,-33.9],[-21.5,-46.6],[-24.4,-45.9],[-25.2,-49.4],[-36.0,-47.0],[-35.2,-43.4],[-60.3,-37.8]],"H":5.0,"bay":104,"tag":"yes"}]},
{"lat":32.698928,"lon":-117.223683,"hd":23.5,"kx":44.4,"ky":16.9,"m":[{"id":1281800952,"ring":[[42.9,15.4],[42.9,-15.3],[-42.9,-15.4],[-42.9,15.4]],"H":12.1,"bay":286,"tag":"yes"}]},
{"lat":32.699155,"lon":-117.224286,"hd":203.7,"kx":44.3,"ky":16.9,"m":[{"id":1281800953,"ring":[[-42.8,-15.4],[-42.8,15.4],[42.8,15.4],[42.8,-15.4]],"H":10.3,"bay":286,"tag":"yes"}]},
{"lat":32.702899,"lon":-117.236203,"hd":117.4,"kx":16.5,"ky":6.9,"m":[{"id":1174558255,"ring":[[-4.5,-3.7],[-15.0,-3.8],[-15.0,5.4],[-4.5,5.4]],"H":8.1,"bay":105,"tag":"yes"},{"id":1174558253,"ring":[[15.0,-5.3],[12.3,-5.3],[5.5,-5.4],[5.5,-3.6],[5.4,5.4],[15.0,5.4]],"H":8.9,"bay":105,"tag":"yes"},{"id":1174558254,"ring":[[5.5,-3.6],[-4.5,-3.7],[-4.5,5.4],[5.4,5.4]],"H":9.3,"bay":105,"tag":"yes"}]},
{"lat":32.708627,"lon":-117.244924,"hd":6.6,"kx":23.4,"ky":14.2,"m":[{"id":1409187660,"ring":[[-16.7,-7.2],[-16.7,12.7],[-1.7,12.7],[-1.7,8.6],[-8.7,8.6],[-8.7,4.1],[21.9,4.1],[21.9,-7.2],[-12.7,-7.2],[-12.7,-12.7],[-21.9,-12.7],[-21.9,-7.2]],"H":9.2,"bay":90,"tag":"detached"}]},
{"lat":32.708012,"lon":-117.244534,"hd":6.0,"kx":21.0,"ky":8.5,"m":[{"id":1409187661,"ring":[[19.5,0.2],[10.2,0.2],[10.2,-3.3],[-1.2,-3.3],[-1.2,-7.0],[-12.0,-7.0],[-12.0,-2.8],[-19.5,-2.8],[-19.5,7.0],[19.5,7.0]],"H":11.6,"bay":90,"tag":"detached"}]},
{"lat":32.70803,"lon":-117.24501,"hd":179.6,"kx":24.7,"ky":17.9,"m":[{"id":526024846,"ring":[[-23.2,2.0],[-23.2,10.8],[-15.7,11.8],[-15.2,15.7],[-8.9,15.7],[-8.9,16.4],[-2.5,16.4],[-2.5,13.3],[2.9,13.7],[2.9,12.4],[8.0,12.3],[8.2,16.3],[16.9,16.4],[17.0,11.3],[23.2,11.4],[22.9,-6.7],[19.1,-6.8],[19.0,-8.6],[20.6,-8.6],[20.6,-15.9],[7.6,-16.4],[7.3,-14.7],[0.2,-14.4],[-0.1,-3.1],[0.3,1.8],[-1.1,1.8],[-1.1,-1.0],[-11.0,-0.8],[-10.9,0.1],[-14.6,0.3],[-14.6,2.5],[-20.9,2.1]],"H":11.4,"bay":90,"tag":"detached"}]},
{"lat":32.704628,"lon":-117.239525,"hd":358.4,"kx":13.7,"ky":6.6,"m":[{"id":1308116943,"ring":[[12.2,1.7],[12.2,-4.3],[-6.2,-4.3],[-6.2,-5.1],[-12.2,-5.1],[-12.2,0.7],[-7.9,4.3],[-4.0,4.3],[-4.0,5.1],[9.2,5.1],[9.2,1.7]],"H":8.1,"bay":99,"tag":"yes"}]},
{"lat":32.709362,"lon":-117.244349,"hd":24.8,"kx":49.3,"ky":17.3,"m":[{"id":1409187659,"ring":[[-9.2,15.8],[5.1,7.1],[0.8,-0.1],[-7.7,5.1],[-33.5,-0.5],[-38.3,-8.4],[-42.7,-9.4],[-47.8,-6.3],[-38.3,9.5]],"H":8.1,"bay":90,"tag":"detached"},{"id":1409187657,"ring":[[36.4,-5.3],[14.6,-15.8],[13.2,-12.8],[10.5,-14.1],[7.7,-8.2],[13.6,-5.4],[10.9,0.2],[16.5,3.0],[18.4,-0.9],[26.3,2.9],[21.3,13.3],[26.1,15.6],[27.3,13.3],[32.5,15.8],[36.9,6.5],[43.2,9.5],[47.8,0.0],[44.6,-1.5],[46.4,-5.5],[38.4,-9.4]],"H":10.2,"bay":90,"tag":"detached"}]},
{"lat":32.708086,"lon":-117.244078,"hd":187.7,"kx":19.7,"ky":14.0,"m":[{"id":1409187662,"ring":[[13.9,12.5],[18.2,2.2],[11.5,-0.6],[11.4,-5.2],[3.7,-5.1],[3.8,-3.6],[-9.6,-3.3],[-9.8,-12.5],[-18.2,-12.3],[-17.9,3.6],[-15.9,4.4],[-15.7,12.5],[-8.8,12.3],[-8.9,8.7],[-3.2,11.1],[2.5,11.0],[3.7,8.2]],"H":11.2,"bay":90,"tag":"detached"}]},
{"lat":32.704298,"lon":-117.235722,"hd":163.4,"kx":6.2,"ky":5.5,"m":[{"id":847373108,"ring":[[-4.7,4.0],[4.7,4.0],[4.7,-4.0],[-4.7,-4.0]],"H":9.8,"bay":100,"tag":"yes"}]},
{"lat":32.703192,"lon":-117.237492,"hd":188.7,"kx":10.4,"ky":7.7,"m":[{"id":1308116535,"ring":[[8.9,6.2],[8.9,-6.2],[-8.9,-6.2],[-8.9,6.2]],"H":9.4,"bay":105,"tag":"yes"}]},
{"lat":32.708104,"lon":-117.24567,"hd":26.5,"kx":16.3,"ky":11.4,"m":[{"id":526024837,"ring":[[-14.8,8.9],[-12.2,8.9],[-12.2,9.9],[-1.1,9.9],[-1.0,4.0],[4.4,4.0],[4.4,9.5],[14.1,9.5],[14.1,-2.5],[14.8,-2.5],[14.8,-8.5],[10.9,-8.5],[10.9,-9.9],[5.0,-9.9],[5.0,-6.7],[-3.8,-6.7],[-4.4,-7.4],[-5.0,-7.8],[-5.0,-9.9],[-12.7,-9.9],[-12.7,-0.8],[-14.8,-0.8]],"H":11.3,"bay":90,"tag":"yes"}]},
{"lat":32.708109,"lon":-117.242661,"hd":8.6,"kx":6.7,"ky":5.5,"m":[{"id":1394562021,"ring":[[-5.2,4.0],[5.2,4.0],[5.2,-4.0],[-5.2,-4.0]],"H":9.8,"bay":92,"tag":"yes"}]},
{"lat":32.703949,"lon":-117.236574,"hd":268.4,"kx":12.0,"ky":10.8,"m":[{"id":1308116928,"ring":[[9.3,-9.3],[-8.9,-9.3],[-8.9,-4.3],[-9.3,-4.3],[-9.3,-3.0],[-10.5,-3.0],[-10.5,1.1],[-9.3,1.1],[-9.3,3.7],[-8.9,3.7],[-8.9,8.2],[0.8,8.2],[0.8,9.3],[5.1,9.3],[5.1,8.2],[9.5,8.2],[9.4,4.8],[10.5,4.7],[10.5,3.5],[9.4,3.5],[9.4,-3.5],[10.5,-3.5],[10.5,-4.7],[9.4,-4.7],[9.4,-6.4],[10.5,-6.4],[10.5,-8.9],[9.3,-8.9]],"H":10.1,"bay":101,"tag":"yes"}]},
{"lat":32.70855,"lon":-117.242775,"hd":50.7,"kx":34.0,"ky":15.5,"m":[{"id":1394562023,"ring":[[-32.5,7.3],[-24.9,14.0],[-17.3,5.5],[-7.7,14.0],[0.5,4.8],[-6.0,-1.0],[-2.8,-4.5],[-13.6,-14.0],[-18.5,-8.5],[-20.0,-9.8],[-23.9,-5.3],[-22.5,-4.0]],"H":9.2,"bay":91,"tag":"detached"},{"id":1394562024,"ring":[[32.5,2.4],[17.3,-11.1],[12.5,-5.8],[15.3,-3.3],[10.6,2.0],[23.0,13.1]],"H":8.4,"bay":94,"tag":"detached"}]},
{"lat":32.703297,"lon":-117.236992,"hd":192.4,"kx":13.6,"ky":9.6,"m":[{"id":1308116924,"ring":[[12.1,-2.2],[12.1,-8.1],[4.3,-8.1],[4.3,-4.4],[-6.3,-4.4],[-6.3,-6.8],[-12.1,-6.8],[-12.1,5.7],[1.6,5.7],[1.6,8.1],[9.1,8.1],[9.1,-2.2]],"H":9.9,"bay":105,"tag":"yes"}]},
{"lat":32.707714,"lon":-117.248364,"hd":274.1,"kx":31.3,"ky":19.5,"m":[{"id":1308102638,"ring":[[28.9,-17.5],[12.1,-18.0],[12.0,-15.2],[10.9,-15.2],[10.8,-11.5],[11.9,-11.4],[11.8,-8.6],[16.1,-8.4],[15.9,-4.6],[9.1,-4.8],[8.9,2.5],[-14.8,1.8],[-14.8,0.9],[-6.7,1.1],[-6.6,-2.0],[-1.9,-1.9],[-1.7,-8.3],[-14.1,-8.7],[-14.3,-2.4],[-14.0,-2.3],[-14.1,-0.6],[-14.7,-0.6],[-14.6,-5.6],[-20.8,-5.8],[-20.8,-7.3],[-22.7,-7.4],[-22.7,-7.7],[-25.5,-7.8],[-25.6,-6.0],[-28.0,-6.1],[-28.1,-4.8],[-29.2,-4.8],[-29.8,14.3],[-28.7,14.3],[-28.7,15.5],[-27.5,15.5],[-27.6,16.6],[-24.8,16.7],[-24.8,17.2],[-22.2,17.3],[-22.2,15.6],[-21.0,15.7],[-21.0,16.9],[-5.9,17.3],[-5.9,16.2],[-5.3,16.2],[-5.4,17.9],[-1.6,18.0],[-1.5,16.4],[-0.8,16.4],[-0.9,17.6],[14.1,18.0],[14.2,16.9],[15.4,17.0],[15.4,15.8],[16.6,15.9],[16.6,14.5],[17.8,14.6],[17.8,15.3],[25.9,15.6],[25.9,14.7],[29.8,14.8],[29.8,13.3],[27.9,13.2],[28.0,12.4],[29.1,12.4],[29.2,8.2],[28.1,8.2],[28.1,7.8],[29.4,7.8],[29.8,-5.2],[28.6,-5.2]],"H":13.8,"bay":90,"tag":"yes"}]},
{"lat":32.707144,"lon":-117.237331,"hd":359.5,"kx":41.7,"ky":12.2,"m":[{"id":31808646,"ring":[[-40.2,-10.7],[-40.2,10.3],[-33.7,10.4],[-3.1,10.5],[27.5,10.6],[40.2,10.7],[39.8,-10.7],[27.5,-10.7],[-3.1,-10.7],[-33.7,-10.7]],"H":12.1,"bay":91,"tag":"yes"}]},
{"lat":32.707006,"lon":-117.238229,"hd":269.5,"kx":32.5,"ky":26.4,"m":[{"id":31808783,"ring":[[-1.0,-24.6],[-0.7,-20.4],[-7.9,-20.4],[-9.0,-20.4],[-9.0,-11.5],[-9.0,2.1],[-31.0,2.4],[-31.0,8.0],[-25.2,8.0],[-24.8,18.0],[-7.9,18.0],[-0.3,18.0],[-0.4,19.1],[-0.7,24.9],[22.5,24.9],[30.7,24.9],[30.7,19.1],[30.9,-11.5],[31.0,-24.9],[22.6,-24.9]],"H":10.9,"bay":91,"tag":"yes"}]},
{"lat":32.710725,"lon":-117.242185,"hd":159.4,"kx":51.0,"ky":28.9,"m":[{"id":1394562029,"ring":[[24.0,-26.4],[21.9,-15.9],[24.0,-15.5],[22.4,-7.6],[27.5,-6.6],[26.3,-0.9],[34.7,0.8],[34.1,3.9],[38.7,4.8],[39.7,-0.2],[45.1,0.9],[49.5,-21.3]],"H":9.9,"bay":104,"tag":"detached"},{"id":1389591043,"ring":[[-49.5,18.4],[-47.8,24.1],[-41.9,22.4],[-40.4,27.4],[-8.1,17.8],[-11.4,7.0]],"H":11.9,"bay":108,"tag":"yes"},{"id":1394562030,"ring":[[20.0,5.4],[3.9,18.0],[11.3,27.4],[27.4,14.8]],"H":8.3,"bay":105,"tag":"yes"},{"id":1394562035,"ring":[[4.0,4.9],[-3.3,11.3],[3.1,18.5],[10.3,12.1]],"H":9.9,"bay":106,"tag":"yes"},{"id":1394562032,"ring":[[-5.0,-25.8],[-3.2,-8.7],[11.6,-10.3],[9.7,-27.4]],"H":8.1,"bay":107,"tag":"detached"},{"id":1394562033,"ring":[[-8.9,-27.9],[-29.1,-24.2],[-25.6,-5.2],[-19.3,-6.4],[-20.3,-12.0],[-14.5,-13.0],[-15.8,-20.1],[-7.7,-21.5]],"H":5.0,"bay":108,"tag":"detached"},{"id":1394562036,"ring":[[-52.3,-14.6],[-50.2,-14.5],[-50.8,-4.6],[-37.9,-3.9],[-37.0,-19.9],[-51.9,-20.8]],"H":5.0,"bay":110,"tag":"detached"}]},
{"lat":32.710031,"lon":-117.241208,"hd":195.0,"kx":41.4,"ky":17.3,"m":[{"id":1394562011,"ring":[[18.7,11.4],[33.4,12.6],[33.2,15.3],[38.6,15.8],[39.9,0.4],[33.8,-0.1],[33.4,4.2],[26.3,3.6],[26.8,-3.3],[14.7,-4.3],[15.6,-15.2],[8.6,-15.8],[7.7,-5.4],[5.1,-5.6],[4.8,-1.3],[3.1,-1.5],[2.5,5.9],[12.1,6.7],[12.5,2.7],[19.4,3.2]],"H":12.5,"bay":98,"tag":"detached"},{"id":1390840300,"ring":[[-30.5,6.7],[-13.4,8.1],[-13.2,6.4],[-5.2,7.1],[-4.5,-1.3],[-6.6,-1.5],[-6.2,-6.9],[-15.4,-7.7],[-15.8,-3.3],[-22.4,-3.8],[-22.6,-1.6],[-39.3,-3.0],[-39.9,4.0],[-37.6,4.2],[-38.5,15.1],[-31.2,15.8]],"H":11.3,"bay":100,"tag":"detached"}]},
{"lat":32.709047,"lon":-117.240188,"hd":282.5,"kx":11.2,"ky":9.6,"m":[{"id":1393844651,"ring":[[9.7,8.1],[9.7,0.4],[7.5,0.4],[7.5,-8.1],[-8.0,-8.1],[-8.0,-0.9],[-9.7,-0.9],[-9.7,8.1]],"H":9.1,"bay":94,"tag":"detached"}]},
{"lat":32.710392,"lon":-117.24337,"hd":201.8,"kx":16.7,"ky":6.3,"m":[{"id":1394562034,"ring":[[-15.2,4.8],[15.2,4.8],[15.2,-2.1],[4.6,-2.1],[4.6,-4.8],[-1.5,-4.8],[-1.5,-1.1],[-15.2,-1.1]],"H":9.1,"bay":108,"tag":"yes"}]},
{"lat":32.707976,"lon":-117.237435,"hd":270.1,"kx":21.2,"ky":11.6,"m":[{"id":1396631162,"ring":[[-19.5,-4.5],[-19.7,10.0],[-9.9,10.1],[-9.9,4.9],[-2.8,5.0],[-2.9,10.0],[7.1,10.1],[7.3,1.4],[19.6,1.5],[19.7,-10.0],[9.7,-10.1],[9.6,-7.6],[0.4,-7.8],[0.3,-2.3],[-8.5,-2.4],[-8.5,-4.4]],"H":12.4,"bay":92,"tag":"detached"}]},
{"lat":32.70889,"lon":-117.241721,"hd":282.0,"kx":42.0,"ky":18.2,"m":[{"id":1394562018,"ring":[[-40.5,-16.7],[-40.5,16.7],[-32.2,16.7],[-32.2,10.6],[-25.8,10.6],[-25.8,-6.6],[-19.9,-6.6],[-19.9,-16.7]],"H":12.4,"bay":94,"tag":"yes"},{"id":1394562015,"ring":[[9.2,5.6],[9.5,-14.4],[-1.6,-14.6],[-1.7,-9.9],[-6.4,-10.0],[-6.3,-14.2],[-14.7,-14.3],[-15.0,5.3]],"H":8.5,"bay":95,"tag":"yes"},{"id":1394562014,"ring":[[40.2,7.1],[40.5,-9.6],[38.3,-9.7],[38.4,-14.6],[21.4,-14.9],[21.3,-7.3],[29.5,-7.1],[29.3,6.9]],"H":11.0,"bay":96,"tag":"yes"},{"id":1394562016,"ring":[[13.8,22.6],[22.8,23.7],[23.9,14.6],[14.8,13.5]],"H":5.0,"bay":95,"tag":"yes"},{"id":1394562017,"ring":[[9.1,17.3],[9.7,11.9],[4.5,11.4],[3.9,16.7]],"H":5.0,"bay":94,"tag":"yes"}]},
{"lat":32.707953,"lon":-117.239594,"hd":85.8,"kx":32.6,"ky":10.7,"m":[{"id":1396628535,"ring":[[-9.6,-9.2],[-31.1,-2.7],[-27.5,9.2],[-6.0,2.7]],"H":11.2,"bay":91,"tag":"yes"},{"id":1396628536,"ring":[[31.1,1.0],[28.1,-8.8],[1.6,-0.5],[4.6,9.2]],"H":11.4,"bay":91,"tag":"detached"},{"id":1396628549,"ring":[[-19.4,9.6],[-15.8,21.3],[-3.5,17.5],[-7.1,5.8]],"H":5.0,"bay":91,"tag":"yes"}]},
{"lat":32.71025,"lon":-117.242623,"hd":165.5,"kx":14.1,"ky":7.8,"m":[{"id":1394562028,"ring":[[12.6,6.3],[12.6,-1.7],[2.7,-1.7],[2.7,-6.3],[-4.1,-6.3],[-4.1,-2.9],[-12.6,-2.9],[-12.6,6.3]],"H":8.7,"bay":105,"tag":"detached"}]},
{"lat":32.709903,"lon":-117.244589,"hd":28.6,"kx":21.3,"ky":11.7,"m":[{"id":1409187653,"ring":[[19.8,-10.2],[-2.4,-10.2],[-2.4,-5.3],[-19.8,-5.3],[-19.8,2.6],[-12.6,2.6],[-12.6,5.9],[-7.6,5.9],[-7.6,10.2],[19.8,10.2]],"H":11.0,"bay":90,"tag":"detached"}]},
{"lat":32.709181,"lon":-117.242851,"hd":3.9,"kx":21.7,"ky":10.9,"m":[{"id":1394562025,"ring":[[-11.9,-4.3],[-20.2,2.5],[-18.0,5.2],[-17.2,7.6],[-15.7,9.4],[-8.4,7.0],[-2.4,2.1],[-0.2,1.4],[1.9,7.7],[10.6,4.9],[14.3,9.4],[20.2,4.6],[17.8,-2.5],[14.4,-1.4],[10.4,-6.3],[7.1,-5.2],[3.6,-9.4]],"H":10.5,"bay":97,"tag":"detached"}]},
{"lat":32.707932,"lon":-117.238697,"hd":104.0,"kx":21.0,"ky":10.9,"m":[{"id":1396631171,"ring":[[19.5,-2.0],[-7.4,-9.2],[-10.5,-9.4],[-19.3,-9.2],[-19.5,9.4],[-10.9,9.4],[-9.7,2.7],[16.9,9.3]],"H":10.9,"bay":91,"tag":"apartments"}]},
{"lat":32.710438,"lon":-117.241519,"hd":11.1,"kx":58.7,"ky":23.0,"m":[{"id":1394562009,"ring":[[-57.2,14.4],[-31.5,14.6],[-31.5,10.2],[-34.9,10.1],[-34.9,1.8],[-57.1,1.6]],"H":11.0,"bay":100,"tag":"detached"},{"id":1394562007,"ring":[[13.9,5.7],[1.4,6.0],[1.5,8.7],[-7.4,8.9],[-7.2,20.1],[7.9,19.7],[7.9,21.3],[14.8,21.1],[14.7,17.0],[22.3,16.8],[22.1,10.4],[14.0,10.6]],"H":9.5,"bay":103,"tag":"detached"},{"id":1390840289,"ring":[[55.9,-21.3],[37.9,-21.5],[37.8,-10.5],[42.1,-10.5],[42.0,-7.6],[47.3,-7.6],[47.3,-3.4],[55.7,-3.2]],"H":9.6,"bay":104,"tag":"detached"},{"id":1394562008,"ring":[[-28.7,21.2],[-11.6,21.5],[-11.3,10.8],[-12.2,10.7],[-11.9,-1.1],[-22.3,-1.3],[-22.6,12.0],[-28.5,11.9]],"H":8.4,"bay":101,"tag":"detached"},{"id":1390840288,"ring":[[57.2,-0.4],[31.4,-0.4],[31.4,21.5],[57.1,21.5]],"H":11.8,"bay":104,"tag":"detached"}]},
{"lat":32.709034,"lon":-117.239212,"hd":101.6,"kx":30.5,"ky":29.2,"m":[{"id":1393844650,"ring":[[-19.4,2.9],[-19.4,-26.8],[-29.0,-26.8],[-29.0,2.9]],"H":9.1,"bay":93,"tag":"apartments"},{"id":1393844639,"ring":[[10.4,-5.4],[10.5,-22.4],[2.9,-22.5],[2.9,-27.7],[-9.9,-27.7],[-10.0,-5.6]],"H":12.4,"bay":93,"tag":"apartments"},{"id":1393844637,"ring":[[-5.4,1.0],[-5.7,27.6],[6.8,27.7],[6.9,24.8],[20.2,24.9],[20.2,22.5],[28.8,22.6],[29.0,5.3],[18.9,5.2],[18.9,3.0],[6.9,2.9],[6.9,1.1]],"H":9.2,"bay":94,"tag":"apartments"},{"id":1393844638,"ring":[[28.2,-4.1],[27.9,-27.4],[12.5,-27.2],[12.8,-3.9]],"H":5.0,"bay":93,"tag":"apartments"}]},
{"lat":32.709704,"lon":-117.241873,"hd":1.8,"kx":12.5,"ky":11.2,"m":[{"id":1394562010,"ring":[[-9.8,9.7],[8.7,9.7],[8.7,3.0],[11.0,2.9],[11.0,-2.1],[6.2,-2.1],[6.2,-5.1],[0.3,-5.1],[0.3,-9.7],[-11.0,-9.7],[-11.0,-6.6],[-3.2,-6.6],[-3.2,1.7],[-9.9,1.7]],"H":11.0,"bay":99,"tag":"detached"}]},
{"lat":32.709662,"lon":-117.240351,"hd":100.7,"kx":40.8,"ky":14.2,"m":[{"id":1393844655,"ring":[[-13.9,12.7],[-13.9,6.3],[-19.5,6.3],[-19.5,4.4],[-29.8,4.4],[-29.8,-12.7],[-37.3,-12.7],[-37.3,-6.9],[-39.3,-6.9],[-39.3,12.7]],"H":10.8,"bay":97,"tag":"detached"},{"id":1393844653,"ring":[[39.3,9.7],[38.8,-6.8],[32.1,-6.6],[32.0,-12.4],[24.0,-12.2],[24.5,3.9],[18.7,4.1],[18.8,10.2]],"H":11.4,"bay":96,"tag":"detached"},{"id":1393844654,"ring":[[16.4,9.0],[16.2,-2.4],[6.4,-2.2],[6.4,-5.8],[-4.6,-5.5],[-4.7,-8.9],[-11.6,-8.7],[-11.2,10.6],[-3.7,10.4],[-3.8,6.9],[8.7,6.7],[8.8,9.1]],"H":8.6,"bay":97,"tag":"detached"}]},
{"lat":32.710621,"lon":-117.244361,"hd":189.1,"kx":19.1,"ky":16.4,"m":[{"id":1409187636,"ring":[[17.5,12.9],[17.6,-0.5],[7.6,-0.5],[7.6,-6.9],[15.3,-6.9],[15.3,-14.9],[-1.3,-14.9],[-1.3,-8.7],[-6.0,-8.7],[-6.0,-4.0],[-12.4,-4.0],[-12.4,-8.0],[-17.5,-8.0],[-17.6,11.2],[-11.7,11.2],[-11.7,14.9],[-5.2,14.9],[-5.2,12.9]],"H":12.7,"bay":90,"tag":"yes"}]},
{"lat":32.710649,"lon":-117.242937,"hd":73.6,"kx":11.9,"ky":9.0,"m":[{"id":1394562031,"ring":[[-10.4,-7.5],[-10.4,7.5],[10.4,7.5],[10.4,-7.5]],"H":10.5,"bay":109,"tag":"yes"}]},
{"lat":32.709907,"lon":-117.245249,"hd":198.2,"kx":29.7,"ky":19.7,"m":[{"id":1409187655,"ring":[[8.8,-18.2],[5.0,-12.7],[4.6,-10.8],[3.2,-8.7],[1.3,0.9],[-4.7,-0.2],[-3.8,-4.9],[-10.0,-6.1],[-9.1,-10.7],[-19.8,-12.8],[-21.2,-10.8],[-25.2,-11.6],[-26.4,-5.1],[-23.4,-4.5],[-20.8,-2.7],[-22.2,4.4],[-26.3,3.6],[-28.2,13.5],[-25.5,14.0],[-21.7,16.6],[-13.4,18.2],[-12.0,10.7],[3.5,13.7],[10.1,18.2],[15.0,11.2],[15.3,11.2],[15.6,9.5],[12.8,7.5],[15.3,-5.1],[26.7,-2.9],[28.2,-11.0],[15.8,-13.4]],"H":10.6,"bay":90,"tag":"detached"},{"id":1409187656,"ring":[[13.5,16.7],[16.9,18.6],[15.0,22.1],[20.5,25.1],[25.8,15.6],[19.6,12.2],[18.2,14.8],[15.4,13.3]],"H":5.0,"bay":90,"tag":"yes"}]},
{"lat":32.708119,"lon":-117.240526,"hd":280.8,"kx":12.2,"ky":10.9,"m":[{"id":1396628531,"ring":[[-8.0,-9.4],[-8.0,2.0],[-10.7,2.0],[-10.7,9.4],[10.7,9.4],[10.7,-4.7],[5.1,-4.7],[5.0,-9.4]],"H":12.7,"bay":91,"tag":"detached"}]},
{"lat":32.709398,"lon":-117.241341,"hd":187.4,"kx":16.3,"ky":16.2,"m":[{"id":1394562012,"ring":[[-8.6,-11.4],[-8.6,5.9],[-14.8,5.9],[-14.8,14.7],[14.8,14.7],[14.8,8.4],[10.8,8.4],[10.8,4.5],[-0.4,4.5],[-0.4,-4.4],[9.3,-4.4],[9.3,-14.7],[1.5,-14.7],[1.5,-11.4]],"H":10.2,"bay":96,"tag":"detached"}]},
{"lat":32.710072,"lon":-117.244034,"hd":193.7,"kx":19.3,"ky":10.2,"m":[{"id":1409187651,"ring":[[17.8,4.1],[17.8,-5.7],[-9.8,-5.7],[-9.8,-8.7],[-17.8,-8.7],[-17.8,-0.8],[-11.9,-0.8],[-11.9,8.7],[-5.6,8.7],[-5.6,4.1]],"H":11.5,"bay":90,"tag":"detached"}]},
{"lat":32.7083,"lon":-117.238234,"hd":190.3,"kx":12.6,"ky":12.1,"m":[{"id":1396631169,"ring":[[-11.1,4.2],[2.5,4.2],[2.5,10.6],[11.1,10.6],[11.1,1.5],[6.2,1.5],[6.2,-10.6],[-5.7,-10.6],[-5.7,-8.6],[-11.1,-8.6]],"H":8.7,"bay":92,"tag":"detached"},{"id":1396631170,"ring":[[7.9,-5.7],[12.5,-5.3],[12.3,-2.4],[15.3,-2.1],[15.9,-11.5],[8.4,-12.0]],"H":5.0,"bay":92,"tag":"yes"}]},
{"lat":32.711055,"lon":-117.244633,"hd":190.0,"kx":17.6,"ky":11.5,"m":[{"id":1409187635,"ring":[[-16.1,10.0],[11.1,10.0],[11.1,-0.1],[16.1,-0.1],[16.1,-5.8],[6.9,-5.8],[6.9,-10.0],[-14.6,-10.0],[-14.6,-2.3],[-10.1,-2.3],[-10.1,1.4],[-16.1,1.4]],"H":8.6,"bay":90,"tag":"detached"}]},
{"lat":32.708955,"lon":-117.238122,"hd":100.0,"kx":45.0,"ky":43.5,"m":[{"id":1392652495,"ring":[[0.8,-41.9],[0.8,-33.0],[40.8,-32.8],[40.8,-41.7]],"H":9.0,"bay":93,"tag":"apartments"},{"id":1392652494,"ring":[[-16.3,-1.2],[-0.3,-1.4],[-0.1,13.5],[15.7,13.3],[15.3,-12.9],[3.2,-12.7],[3.2,-10.3],[-1.2,-10.3],[-1.7,-42.0],[-17.0,-41.8]],"H":11.6,"bay":93,"tag":"apartments"},{"id":1392652485,"ring":[[36.1,-19.0],[35.7,-29.1],[7.2,-28.1],[7.5,-18.0]],"H":11.0,"bay":93,"tag":"apartments"},{"id":1392652487,"ring":[[-43.1,14.7],[-9.6,13.6],[-10.0,2.2],[-43.5,3.3]],"H":12.8,"bay":93,"tag":"yes"},{"id":1392652490,"ring":[[40.7,15.6],[22.3,15.6],[22.3,29.7],[17.6,29.7],[17.6,25.2],[8.2,25.2],[8.2,19.4],[-0.1,19.4],[-0.1,42.0],[22.3,42.0],[22.3,41.2],[40.7,41.2]],"H":8.3,"bay":93,"tag":"apartments"},{"id":1392652484,"ring":[[42.8,-14.4],[19.4,-13.8],[19.6,-7.7],[26.9,-7.9],[27.5,12.6],[43.5,12.1]],"H":9.0,"bay":93,"tag":"apartments"},{"id":1392652486,"ring":[[-30.5,-10.4],[-46.7,-9.9],[-46.4,1.1],[-30.1,0.6]],"H":5.0,"bay":93,"tag":"detached"},{"id":1392652491,"ring":[[-26.0,-14.1],[-26.3,-28.1],[-45.7,-27.8],[-45.5,-13.8]],"H":5.0,"bay":93,"tag":"yes"},{"id":1392652492,"ring":[[-40.2,-41.6],[-48.3,-41.7],[-48.5,-30.2],[-40.4,-30.0]],"H":5.0,"bay":93,"tag":"detached"},{"id":1392652493,"ring":[[-23.4,-31.1],[-24.1,-46.4],[-31.2,-46.0],[-30.5,-30.8]],"H":5.0,"bay":93,"tag":"detached"},{"id":1392652488,"ring":[[-28.4,19.2],[-28.1,29.2],[-18.3,28.9],[-17.8,42.0],[-5.2,41.6],[-5.7,26.3],[-9.3,26.4],[-9.5,18.5]],"H":5.0,"bay":94,"tag":"yes"},{"id":1392652489,"ring":[[-45.5,45.5],[-38.0,45.2],[-38.1,42.5],[-27.3,42.2],[-27.5,36.2],[-32.2,36.4],[-32.6,23.0],[-46.1,23.3]],"H":5.0,"bay":94,"tag":"yes"}]},
{"lat":32.708591,"lon":-117.239537,"hd":8.0,"kx":7.8,"ky":5.7,"m":[{"id":1396628543,"ring":[[6.3,-4.2],[-6.3,-4.2],[-6.3,4.2],[6.3,4.2]],"H":8.1,"bay":93,"tag":"yes"}]},
{"lat":32.711532,"lon":-117.243438,"hd":355.7,"kx":25.0,"ky":12.5,"m":[{"id":1394562040,"ring":[[-11.8,-3.0],[-14.1,-11.0],[-23.5,-8.3],[-18.0,11.0],[-9.0,8.5],[-9.6,6.3],[-2.8,4.4],[-5.4,-4.8]],"H":12.0,"bay":117,"tag":"detached"},{"id":1394562042,"ring":[[-0.0,2.3],[2.9,8.6],[6.5,7.0],[8.4,11.0],[23.5,4.1],[18.8,-6.3]],"H":8.1,"bay":119,"tag":"detached"}]},
{"lat":32.712099,"lon":-117.244048,"hd":308.5,"kx":50.8,"ky":35.3,"m":[{"id":1409187650,"ring":[[-28.9,-8.6],[-41.6,15.8],[-42.9,15.1],[-49.3,27.4],[-37.2,33.8],[-32.2,24.2],[-23.8,28.5],[-17.7,16.9],[-25.6,12.8],[-22.8,7.5],[-16.0,11.0],[-10.7,0.9]],"H":9.9,"bay":90,"tag":"detached"},{"id":1409187647,"ring":[[49.3,22.9],[22.8,8.6],[16.9,19.5],[43.4,33.8]],"H":13.0,"bay":90,"tag":"detached"},{"id":1409187648,"ring":[[4.2,-3.1],[-2.4,11.4],[9.3,16.8],[15.9,2.2]],"H":8.9,"bay":90,"tag":"yes"},{"id":1409187666,"ring":[[33.8,0.6],[46.1,-22.8],[34.6,-28.8],[33.0,-25.9],[17.9,-33.8],[12.4,-23.3],[28.4,-14.9],[23.2,-4.9]],"H":10.5,"bay":90,"tag":"detached"},{"id":1409187649,"ring":[[-15.2,18.2],[-19.6,26.7],[-12.2,30.6],[-7.8,22.0]],"H":5.0,"bay":90,"tag":"yes"},{"id":1409187665,"ring":[[-13.8,-43.9],[-23.8,-25.2],[-9.0,-17.3],[-6.2,-22.4],[4.3,-16.7],[14.8,-36.3],[6.2,-40.9],[0.7,-30.7],[-7.8,-35.2],[-5.5,-39.5]],"H":5.0,"bay":90,"tag":"detached"}]},
{"lat":32.70972,"lon":-117.238857,"hd":102.5,"kx":14.3,"ky":6.5,"m":[{"id":1391157023,"ring":[[12.8,5.0],[12.8,-5.0],[-12.8,-5.0],[-12.8,3.9],[-5.6,3.9],[-5.6,5.0]],"H":11.0,"bay":95,"tag":"detached"}]},
{"lat":32.709834,"lon":-117.239244,"hd":102.0,"kx":11.4,"ky":11.0,"m":[{"id":1391157026,"ring":[[-9.9,-2.6],[-9.9,9.5],[8.2,9.5],[8.2,3.8],[9.9,3.8],[9.9,-9.4],[1.7,-9.5],[1.7,-2.6]],"H":10.3,"bay":96,"tag":"detached"}]},
{"lat":32.708482,"lon":-117.237287,"hd":281.4,"kx":14.1,"ky":12.1,"m":[{"id":1392652483,"ring":[[10.6,2.5],[10.6,-10.6],[-12.6,-10.6],[-12.6,10.6],[12.6,10.6],[12.6,2.5]],"H":11.9,"bay":93,"tag":"apartments"}]},
{"lat":32.711631,"lon":-117.244862,"hd":286.2,"kx":35.5,"ky":12.7,"m":[{"id":1409187644,"ring":[[-32.0,-8.3],[-34.0,7.1],[-3.1,11.2],[-1.1,-4.2]],"H":10.6,"bay":90,"tag":"detached"},{"id":1409187643,"ring":[[0.5,8.4],[32.1,11.2],[34.0,-10.4],[24.9,-11.2],[24.5,-7.0],[17.1,-7.7],[16.7,-3.3],[19.3,-3.0],[18.8,1.6],[8.5,0.7],[8.9,-3.5],[1.6,-4.2]],"H":11.6,"bay":90,"tag":"detached"}]},
{"lat":32.708993,"lon":-117.237253,"hd":10.4,"kx":21.8,"ky":18.2,"m":[{"id":1392652480,"ring":[[-5.9,15.7],[-0.3,15.7],[-0.3,5.8],[8.6,5.8],[8.6,9.2],[20.3,9.1],[20.2,-6.6],[10.2,-6.6],[10.2,-11.9],[2.0,-11.8],[2.0,-9.7],[-6.1,-9.7]],"H":8.1,"bay":93,"tag":"detached"},{"id":1392652481,"ring":[[-20.3,-8.3],[-20.3,16.7],[-10.3,16.7],[-10.3,-16.7],[-17.5,-16.7],[-17.5,-8.3]],"H":9.6,"bay":93,"tag":"detached"}]},
{"lat":32.709339,"lon":-117.239492,"hd":11.8,"kx":13.1,"ky":7.7,"m":[{"id":1393844648,"ring":[[-11.6,6.2],[8.9,6.2],[8.9,0.7],[11.6,0.7],[11.6,-2.9],[-2.9,-2.9],[-2.9,-6.2],[-11.6,-6.2]],"H":9.7,"bay":94,"tag":"yes"}]},
{"lat":32.70948,"lon":-117.239075,"hd":101.5,"kx":8.3,"ky":7.5,"m":[{"id":1393844642,"ring":[[6.8,-6.0],[-6.8,-6.0],[-6.8,6.0],[6.8,6.0]],"H":9.4,"bay":95,"tag":"detached"}]},
{"lat":32.71159,"lon":-117.242745,"hd":189.5,"kx":34.8,"ky":32.4,"m":[{"id":1394562039,"ring":[[22.9,-28.7],[1.8,-28.8],[1.8,-21.6],[5.0,-21.6],[5.0,-15.9],[22.8,-15.8],[22.8,-13.0],[33.3,-12.9],[33.3,-20.5],[29.4,-20.5],[29.4,-26.7],[22.9,-26.7]],"H":9.4,"bay":115,"tag":"detached"},{"id":1389591039,"ring":[[-17.4,11.9],[-24.1,24.2],[-30.3,20.8],[-33.3,26.3],[-24.8,30.9],[-22.4,26.5],[-15.5,30.2],[-8.2,16.9]],"H":9.7,"bay":114,"tag":"detached"},{"id":1394562038,"ring":[[-18.0,7.2],[-10.7,6.1],[-11.8,-1.8],[-5.0,-6.0],[-5.7,-11.0],[0.0,-1.7],[5.4,-5.0],[1.2,-11.7],[0.6,-16.5],[-5.0,-25.6],[-10.4,-22.3],[-12.2,-25.2],[-20.4,-20.2],[-27.0,-30.9],[-33.3,-27.1],[-33.1,-25.3],[-24.6,-11.4],[-24.5,-11.0],[-22.0,-6.8],[-21.4,-3.1],[-18.9,1.1]],"H":9.9,"bay":116,"tag":"detached"},{"id":1394562037,"ring":[[33.5,0.0],[27.3,19.1],[32.0,20.7],[32.1,20.4],[41.7,23.6],[43.5,18.0],[39.3,16.6],[41.2,11.0],[45.2,12.3],[47.7,4.6]],"H":5.0,"bay":112,"tag":"detached"}]},
{"lat":32.71029,"lon":-117.239949,"hd":9.9,"kx":15.1,"ky":9.2,"m":[{"id":1390840297,"ring":[[-13.6,-7.7],[-13.6,7.7],[-5.2,7.7],[-5.2,3.5],[13.6,3.5],[13.6,-7.0],[-7.7,-7.0],[-7.7,-7.7]],"H":12.7,"bay":99,"tag":"detached"}]},
{"lat":32.712223,"lon":-117.242703,"hd":199.9,"kx":23.7,"ky":13.1,"m":[{"id":1389591032,"ring":[[22.2,11.6],[22.2,-11.6],[11.8,-11.6],[11.8,-2.5],[13.8,-2.5],[13.8,1.7],[8.9,1.7],[8.9,-0.8],[-5.2,-0.8],[-5.2,-9.0],[-14.5,-9.0],[-14.5,0.8],[-22.2,0.8],[-22.2,6.6],[-13.0,6.6],[-13.0,11.6]],"H":12.3,"bay":117,"tag":"detached"}]},
{"lat":32.709891,"lon":-117.237882,"hd":282.7,"kx":44.7,"ky":43.7,"m":[{"id":1287393347,"ring":[[-8.0,42.2],[-4.9,38.7],[-18.7,1.1],[-43.2,1.1],[-43.2,42.2]],"H":12.6,"bay":95,"tag":"apartments"},{"id":1392652477,"ring":[[42.7,-14.0],[25.1,-14.1],[25.0,11.8],[6.7,11.7],[6.5,40.7],[24.7,40.8],[24.7,34.1],[23.9,34.1],[24.0,28.3],[25.3,28.4],[25.3,24.7],[23.6,24.7],[23.7,18.5],[24.8,18.5],[24.8,14.3],[42.9,14.5],[42.9,7.8],[41.6,7.8],[41.6,1.9],[43.2,2.0],[43.2,-0.9],[41.2,-0.9],[41.2,-8.4],[42.7,-8.4]],"H":10.4,"bay":96,"tag":"yes"},{"id":1287393350,"ring":[[19.3,-42.2],[6.2,-42.2],[6.2,-5.2],[19.2,-5.2]],"H":11.8,"bay":96,"tag":"yes"},{"id":1287393348,"ring":[[-17.6,-15.1],[-41.4,-15.1],[-41.4,-1.9],[-17.7,-2.0],[-17.7,-5.4],[-15.7,-5.4],[-15.7,-11.8],[-17.6,-11.8]],"H":5.0,"bay":96,"tag":"yes"},{"id":1287393349,"ring":[[21.8,-45.3],[21.7,-16.9],[46.3,-16.8],[46.3,-45.2]],"H":5.0,"bay":97,"tag":"yes"},{"id":1287393351,"ring":[[-42.0,-19.0],[-26.4,-18.9],[-26.4,-44.3],[-41.9,-44.3]],"H":5.0,"bay":96,"tag":"yes"},{"id":1287393352,"ring":[[-10.0,-46.9],[-9.8,-33.0],[-2.7,-33.1],[-2.6,-30.7],[3.5,-30.8],[3.5,-35.2],[5.0,-35.2],[4.9,-43.9],[-1.0,-43.8],[-1.0,-44.9],[-5.5,-44.8],[-5.5,-47.0]],"H":4.4,"bay":97,"tag":"house"},{"id":1287393353,"ring":[[-12.5,-42.7],[-20.5,-43.9],[-21.9,-35.2],[-24.1,-35.5],[-24.9,-30.4],[-12.2,-28.3],[-11.0,-35.9],[-13.5,-36.3]],"H":5.0,"bay":96,"tag":"yes"},{"id":1390689142,"ring":[[45.2,43.1],[45.5,33.1],[32.7,32.8],[32.5,42.8]],"H":5.0,"bay":95,"tag":"yes"}]},
{"lat":32.712467,"lon":-117.243237,"hd":17.6,"kx":50.6,"ky":20.4,"m":[{"id":1389591030,"ring":[[8.6,-18.9],[-4.0,0.9],[-0.9,2.9],[-4.9,9.1],[3.5,14.5],[14.5,-2.9],[18.2,-0.5],[14.2,5.8],[20.5,9.8],[25.6,1.9],[31.7,5.8],[35.3,18.9],[49.1,15.2],[46.1,4.1],[46.7,3.2],[43.3,-9.2],[32.9,-6.4],[29.1,-8.8],[25.9,-8.0]],"H":12.3,"bay":122,"tag":"detached"},{"id":1409187664,"ring":[[-34.7,18.9],[-33.1,2.1],[-23.6,3.0],[-24.6,13.6],[-13.0,14.7],[-12.1,5.8],[-15.8,5.5],[-14.9,-3.8],[-19.2,-4.2],[-18.5,-11.5],[-44.1,-13.9],[-44.6,-9.1],[-47.6,-9.4],[-49.1,6.3],[-46.8,6.6],[-47.9,17.7]],"H":9.2,"bay":122,"tag":"detached"}]},
{"lat":32.711799,"lon":-117.241854,"hd":174.2,"kx":29.6,"ky":13.5,"m":[{"id":1389591035,"ring":[[19.0,12.0],[28.1,-4.7],[16.5,-11.1],[10.0,0.8],[5.1,-1.9],[1.0,5.6],[8.1,9.5],[9.6,6.8]],"H":9.5,"bay":110,"tag":"detached"},{"id":1389591033,"ring":[[-5.0,7.0],[-0.8,3.4],[-7.8,-4.9],[-6.0,-6.5],[-10.7,-12.0],[-28.1,2.9],[-20.4,12.0],[-9.0,2.3]],"H":12.2,"bay":111,"tag":"detached"}]},
{"lat":32.711291,"lon":-117.240818,"hd":10.1,"kx":30.9,"ky":18.7,"m":[{"id":1390840285,"ring":[[-14.3,17.2],[-14.3,3.6],[-7.7,3.6],[-7.7,7.2],[-0.6,7.2],[-0.6,-16.0],[-15.0,-16.0],[-15.0,-17.2],[-23.7,-17.2],[-23.7,-10.8],[-29.4,-10.8],[-29.4,-0.7],[-26.6,-0.7],[-26.6,4.8],[-23.1,4.8],[-23.1,17.2]],"H":12.0,"bay":105,"tag":"detached"},{"id":1389591044,"ring":[[10.4,7.0],[10.3,14.9],[29.2,15.1],[29.4,-2.0],[15.0,-2.1],[15.0,7.1]],"H":11.9,"bay":106,"tag":"detached"}]},
{"lat":32.71182,"lon":-117.24121,"hd":11.9,"kx":44.1,"ky":17.6,"m":[{"id":1389591041,"ring":[[-6.5,-10.4],[-12.1,0.2],[-10.3,1.2],[-12.6,5.4],[-7.4,8.2],[-8.2,9.8],[1.6,15.0],[5.1,8.3],[1.8,6.5],[11.2,-11.0],[1.7,-16.1],[-2.5,-8.2]],"H":11.6,"bay":109,"tag":"detached"},{"id":1389591046,"ring":[[14.5,6.5],[15.1,16.1],[42.6,14.4],[42.1,4.9]],"H":9.7,"bay":111,"tag":"detached"},{"id":1389591036,"ring":[[-21.5,0.2],[-38.5,-3.9],[-42.6,13.3],[-31.0,16.1],[-30.1,12.2],[-21.4,14.2],[-18.9,3.7],[-22.1,3.0]],"H":10.7,"bay":108,"tag":"detached"}]},
{"lat":32.709732,"lon":-117.237147,"hd":192.8,"kx":26.5,"ky":9.2,"m":[{"id":1387053890,"ring":[[-2.1,-7.7],[-2.1,7.7],[6.4,7.7],[6.4,6.1],[25.0,6.1],[25.0,-7.7]],"H":8.4,"bay":95,"tag":"detached"},{"id":1387053891,"ring":[[-24.9,-7.7],[-25.0,-1.1],[-22.7,-1.1],[-22.7,1.8],[-22.1,1.8],[-22.2,5.8],[-16.6,5.8],[-16.6,2.1],[-13.5,2.1],[-13.9,0.8],[-4.5,0.9],[-4.4,-7.5]],"H":8.4,"bay":96,"tag":"detached"}]},
{"lat":32.711129,"lon":-117.240251,"hd":8.7,"kx":22.8,"ky":15.8,"m":[{"id":1390840287,"ring":[[-21.3,5.2],[-21.3,14.0],[-6.9,14.0],[-6.9,11.5],[-2.6,11.5],[-2.6,-14.3],[-15.5,-14.3],[-15.5,5.2]],"H":9.9,"bay":103,"tag":"detached"},{"id":1390840284,"ring":[[1.7,-2.7],[2.1,14.3],[21.3,13.9],[20.9,-3.2]],"H":10.1,"bay":103,"tag":"detached"}]},
{"lat":32.710606,"lon":-117.240476,"hd":10.9,"kx":19.9,"ky":8.8,"m":[{"id":1390840292,"ring":[[-18.4,7.3],[18.4,7.3],[18.4,-7.3],[0.3,-7.3],[0.3,-2.6],[-11.4,-2.6],[-11.4,-6.3],[-18.4,-6.3]],"H":10.8,"bay":101,"tag":"detached"}]},
{"lat":32.71313,"lon":-117.244323,"hd":152.4,"kx":61.7,"ky":23.9,"m":[{"id":1409187670,"ring":[[-60.2,-7.6],[-45.2,21.3],[-23.6,10.1],[-23.4,9.8],[-20.8,12.6],[-17.2,9.3],[-14.7,12.1],[-8.6,8.9],[3.9,22.4],[9.0,17.7],[6.2,12.2],[1.7,7.3],[-1.1,2.0],[-4.3,-1.5],[-7.2,-0.0],[-13.0,-6.1],[-16.4,-12.6],[-30.1,-5.5],[-31.5,-4.2],[-39.3,-0.2],[-46.7,-14.6]],"H":12.5,"bay":90,"tag":"detached"},{"id":1409187672,"ring":[[10.8,-22.4],[0.4,-14.4],[2.8,-11.3],[-1.6,-7.8],[3.1,-1.6],[6.2,-4.0],[11.5,-0.4],[12.8,1.3],[19.0,5.6],[22.9,2.5],[25.2,5.4],[32.3,-4.9],[26.2,-9.1],[27.2,-10.6],[17.4,-17.3],[16.5,-18.5]],"H":11.3,"bay":90,"tag":"detached"},{"id":1409187673,"ring":[[43.8,-5.0],[26.1,8.8],[30.8,14.8],[38.9,8.4],[46.3,17.7],[47.4,16.8],[51.8,22.4],[60.2,15.9]],"H":11.3,"bay":90,"tag":"detached"}]},
{"lat":32.710173,"lon":-117.238927,"hd":141.5,"kx":38.8,"ky":20.9,"m":[{"id":1394560287,"ring":[[-30.1,19.4],[-9.0,-5.6],[-18.6,-13.7],[-23.8,-7.5],[-21.4,-5.4],[-37.3,13.4]],"H":10.6,"bay":98,"tag":"detached"},{"id":1391157031,"ring":[[11.0,-19.4],[-6.4,1.0],[14.2,18.6],[17.6,14.6],[23.2,19.4],[37.3,2.9]],"H":9.4,"bay":97,"tag":"yes"},{"id":1391157024,"ring":[[40.4,-3.1],[46.7,-10.4],[33.9,-21.4],[27.6,-14.1]],"H":5.0,"bay":96,"tag":"detached"},{"id":1391157030,"ring":[[11.0,32.3],[18.1,24.1],[7.3,14.8],[0.2,23.0]],"H":5.0,"bay":97,"tag":"detached"},{"id":1394560286,"ring":[[-35.1,-14.5],[-50.2,4.5],[-43.9,9.5],[-28.8,-9.4]],"H":5.0,"bay":99,"tag":"detached"},{"id":1394560288,"ring":[[-21.7,13.5],[-29.5,22.1],[-24.5,26.6],[-16.7,18.0]],"H":5.0,"bay":98,"tag":"detached"},{"id":1394560290,"ring":[[-26.0,-29.0],[-31.6,-23.4],[-22.8,-14.5],[-17.1,-20.1]],"H":5.0,"bay":98,"tag":"yes"},{"id":1394560291,"ring":[[-5.2,16.6],[-10.6,23.6],[-5.9,27.3],[-0.4,20.2]],"H":5.0,"bay":97,"tag":"yes"}]},
{"lat":32.710777,"lon":-117.238964,"hd":102.0,"kx":7.4,"ky":7.3,"m":[{"id":1390840271,"ring":[[-5.9,-5.8],[-5.9,5.8],[5.9,5.8],[5.9,-5.8]],"H":9.2,"bay":99,"tag":"detached"}]},
{"lat":32.711593,"lon":-117.240203,"hd":16.7,"kx":17.1,"ky":10.0,"m":[{"id":1390840283,"ring":[[-7.8,5.0],[9.0,6.1],[9.0,8.2],[14.3,8.5],[15.6,-8.2],[14.2,-8.5],[11.7,-6.6],[10.5,-5.6],[10.2,-3.8],[8.5,-3.7],[8.1,-6.2],[7.3,-6.6],[7.4,-7.3],[6.1,-7.7],[4.9,-8.1],[3.7,-8.2],[2.6,-8.1],[1.2,-7.7],[1.0,-6.8],[0.2,-6.3],[-0.3,-2.7],[-2.4,-2.8],[-2.7,-4.2],[-4.3,-6.0],[-8.9,-6.3],[-9.8,-5.1],[-10.1,-4.4],[-11.0,-4.1],[-12.7,-3.9],[-13.2,1.7],[-15.3,1.8],[-15.6,8.0],[-8.2,8.5]],"H":8.2,"bay":104,"tag":"detached"}]},
{"lat":32.710978,"lon":-117.239867,"hd":102.7,"kx":9.0,"ky":9.0,"m":[{"id":1390840286,"ring":[[-1.9,-4.8],[-7.5,-4.8],[-7.5,7.5],[7.5,7.5],[7.5,-0.9],[4.5,-0.9],[4.5,-7.5],[-1.9,-7.5]],"H":8.3,"bay":101,"tag":"detached"}]},
{"lat":32.71045,"lon":-117.239364,"hd":13.4,"kx":12.6,"ky":6.2,"m":[{"id":1394560285,"ring":[[11.1,-2.6],[6.3,-2.6],[6.3,-4.7],[-11.1,-4.7],[-11.1,4.7],[11.1,4.7]],"H":9.0,"bay":99,"tag":"detached"}]},
{"lat":32.714764,"lon":-117.250217,"hd":192.0,"kx":39.2,"ky":17.1,"m":[{"id":43445161,"ring":[[-37.7,-12.4],[-37.6,-0.6],[-37.7,11.7],[-26.2,11.6],[-7.9,10.5],[-7.3,15.6],[1.0,14.9],[1.3,10.0],[7.4,12.2],[26.3,12.1],[35.8,10.0],[37.7,4.7],[36.2,-15.4],[23.9,-15.5],[-7.2,-15.6],[-8.4,-10.1],[-20.9,-9.5],[-21.8,-12.9]],"H":11.6,"bay":90,"tag":"university"}]}]

for _i, _d in enumerate(_HM): _hm_hero(_d, _i + 1)
