# coronado_town.py: the Hotel del Coronado (1888), the one big iconic Coronado structure that stands up over the town behind the bay shore as seen from the
# Embarcadero spawn (32.709, -117.182): it is ~3.1 km almost due south, its red conical Crown Room roof (~38 m) and 17 m red roofs clear the 8 m houses in front.
# exec'd into blender_sandiego_heroes.py; defines and calls coronado_hotel_del() (one new hero). Local frame heading 150 (the beach / Ocean Blvd runs
# NNW-SSE): x along the shore, y to the left = inland (toward the bay side we see). Origin = the hotel centre. Not OSM-exact: a four-wing ring of 7-storey
# white Victorian wings (200 x 90 m outer, 18 m wings round a courtyard), red hip roofs, a big conical Crown Room rotunda on the inland wing, four corner
# turrets. Keep-out box covers the whole ring so the flat OSM extrusions do not double up.
# Detail pass (quality pass, ~3.5k tris): the sailor sees the +y (bay / inland) face and the two end faces, so those get the full treatment:
#   paired windows per bay with mullions between pilaster strips, plinth / belt / lintel / sill / cornice bands, a ground-floor veranda (roof slab, posts,
#   rails) on the long bay face, two gabled cross-pavilions with rake boards and an oculus; shingle courses on the red hip roofs, ridge caps, gabled dormers
#   on every outer slope, brick chimneys with caps and pots; the Crown Room is now a full-height round tower (the old drum floated at roof level and
#   overhung the wall) with 16 facets of windows and pilasters, cornice, a red cone with course beads and eight gablets, and a lantern with finial;
#   the four corner turrets run down to the ground with window rings, cornices, courses and finials.
# Heights, footprint, heading, anchor and keep-out are unchanged. Windows use two groups ("window" mostly, "darkglass" for a few) for tone variation.
import random as _ctr

def _ct_out(h, g, pts, c):
    """Polygon wound so its normal points away from the interior point c."""
    n = [0.0, 0.0, 0.0]
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    m = [sum(p[k] for p in pts) / len(pts) for k in range(3)]
    h.poly(g, pts if sum(n[k] * (m[k] - c[k]) for k in range(3)) >= 0 else pts[::-1])

def _ct_rib(h, a, b, g="terracotta", w=0.09, ht=0.11):
    """A low triangular shingle course from a to b lying on a roof surface (two visible faces)."""
    d = [b[i] - a[i] for i in range(3)]; L = math.sqrt(sum(x * x for x in d))
    if L < 1e-6: return
    e = [x / L for x in d]; sd = (-e[1], e[0], 0.0); sl = math.hypot(sd[0], sd[1])
    if sl < 1e-6: return
    sd = (sd[0] / sl, sd[1] / sl, 0.0); nn = cross(sd, e); nn = tuple(-x for x in nn) if nn[2] < 0 else nn
    P = lambda q, k, m: (q[0] + sd[0] * w * k + nn[0] * ht * m, q[1] + sd[1] * w * k + nn[1] * ht * m, q[2] + sd[2] * w * k + nn[2] * ht * m)
    c = ((a[0] + b[0]) / 2 - nn[0], (a[1] + b[1]) / 2 - nn[1], (a[2] + b[2]) / 2 - nn[2])
    _ct_out(h, g, [P(a, -1, 0), P(b, -1, 0), P(b, 0, 1), P(a, 0, 1)], c)
    _ct_out(h, g, [P(a, 1, 0), P(b, 1, 0), P(b, 0, 1), P(a, 0, 1)], c)

def _ct_dormer(h, fr, t, zr0, k, d_f, hw=1.0, hwall=1.9, rise=1.15, g="terracotta", wall="paint"):
    """Gabled dormer on a roof slope. fr = (ox, oy, ux, uy): ridge-line origin and outward unit vector; t = position along the ridge; the slope falls from
    zr0 at distance d = 0 to zr0 - k d. The dormer's front wall stands at d_f."""
    ox, oy, ux, uy = fr
    f = lambda tt, d, z: (ox - uy * tt + ux * d, oy + ux * tt + uy * d, z)
    zf = zr0 - k * d_f; zt = zf + hwall; zr = zt + rise
    d_e = (zr0 - zt) / k; d_rb = (zr0 - zr) / k
    cen = f(t, (d_f + d_rb) / 2, (zf + zr) / 2 - 0.2)
    _ct_out(h, wall, [f(t - hw, d_f, zf - 0.3), f(t + hw, d_f, zf - 0.3), f(t + hw, d_f, zt), f(t, d_f, zr), f(t - hw, d_f, zt)], cen)
    for sg in (-1, 1):
        _ct_out(h, wall, [f(t + sg * hw, d_f, zf), f(t + sg * hw, d_f, zt), f(t + sg * hw, d_e, zt)], cen)
        _ct_out(h, g, [f(t + sg * hw * 1.12, d_f + 0.25, zt - 0.05), f(t, d_f + 0.25, zr + 0.12), f(t, d_rb, zr), f(t + sg * hw * 1.12, d_e, zt - 0.05)], cen)
    _ct_out(h, ("darkglass" if _ctr.random() < 0.15 else "window"), [f(t - hw + 0.3, d_f - 0.05, zf + 0.15), f(t + hw - 0.3, d_f - 0.05, zf + 0.15), f(t + hw - 0.3, d_f - 0.05, zt - 0.15), f(t - hw + 0.3, d_f - 0.05, zt - 0.15)], cen)
    return f

def _ct_facade(h, axis, pos, out, t0, t1, bay, skip=(), mull=True, pil=True, bands=True, floors=((1.15, 3.8), (6.0, 8.6), (11.0, 13.6)), prox=0.3, z_top=14.8):
    """Wall detail on a face: axis 'y' = the wall lies at y = pos running along x (out = +1 faces +y), 'x' = at x = pos running along y.
    Paired windows per bay between pilaster strips, with sill / lintel / belt / plinth / cornice bands, in segments clear of the skip ranges."""
    def pt(t, d, z): return (t, pos + out * d, z) if axis == "y" else (pos + out * d, t, z)
    flip = (axis == "y") == (out > 0)
    def wq(a, b, z0, z1, d, g):
        q = [pt(a, d, z0), pt(b, d, z0), pt(b, d, z1), pt(a, d, z1)]
        h.poly(g, q[::-1] if flip else q)
    def bx(a, b, d0, d1, z0, z1, g="paint"):
        if axis == "y":
            y0, y1 = (pos + d0, pos + d1) if out > 0 else (pos - d1, pos - d0); h.box(g, a, b, y0, y1, z0, z1, top=False)
        else:
            x0, x1 = (pos + d0, pos + d1) if out > 0 else (pos - d1, pos - d0); h.box(g, x0, x1, a, b, z0, z1, top=False)
    # segments between the skip ranges
    cuts = sorted(skip); segs = []; cur = t0
    for a, b in cuts:
        if a > cur + 3: segs.append((cur, min(a, t1)))
        cur = max(cur, b)
    if cur < t1 - 3: segs.append((cur, t1))
    for s0, s1 in segs:
        n = max(1, int(round((s1 - s0) / bay))); w = (s1 - s0) / n
        if bands:
            bx(s0, s1, 0, 0.30, 0.0, 0.95); bx(s0, s1, 0, 0.22, 4.9, 5.35); bx(s0, s1, 0, 0.22, 9.9, 10.35)
            bx(s0, s1, 0, 0.55, 14.1, z_top - 0.1)
            for (z0, z1) in floors:
                bx(s0, s1, 0, 0.30, z0 - 0.28, z0 - 0.02); bx(s0, s1, 0, 0.18, z1 + 0.02, z1 + 0.28)
        for i in range(n):
            a = s0 + i * w; b = a + w
            if pil: bx(a - 0.28, a + 0.28, 0, 0.36, 0.95, 14.1)
            m = 0.75; gap = 0.34 if mull else 0.0
            ww = (w - 2 * m - gap) / 2
            for (z0, z1) in floors:
                for j in range(2):
                    wa = a + m + j * (ww + gap); wb = wa + ww
                    wq(wa, wb, z0, z1, prox * 0.1 + 0.04, "darkglass" if _ctr.random() < 0.10 else "window")
                if mull: wq((a + b) / 2 - 0.12, (a + b) / 2 + 0.12, z0, z1, 0.1, "paint")
        if pil: bx(s1 - 0.28, s1 + 0.28, 0, 0.36, 0.95, 14.1)
    return segs

def _ct_chimney(h, x, y, z0, z1, w=0.85, cx_rot=0.0):
    h.obox("terracotta", x, y, cx_rot, w, w * 0.8, z0, z1)
    h.obox("concrete", x, y, cx_rot, w + 0.2, w * 0.8 + 0.2, z1, z1 + 0.3)
    h.obox("terracotta", x, y, cx_rot, 0.22, 0.22, z1 + 0.3, z1 + 1.2, top=False)

def coronado_hotel_del():
    _ctr.seed(1888)
    h = Hero("Hotel del Coronado", 32.6810, -117.1783, 150.0, 108.0, 52.0)
    OX, OY, IX, IY, W = 95.0, 42.0, 77.0, 24.0, 15.0     # outer / inner half extents; wall height
    ZR, ZE, OV = W + 5.5, W - 0.2, 0.8                   # ridge z, eave z, eave overhang
    HW = 9.8                                             # half width of a wing roof incl. overhang ((18 + 2 * 0.8) / 2 = 9.8)
    K = (ZR - ZE) / HW                                   # roof pitch (rise per metre)
    wings = [(-OX, OX, -OY, -IY), (-OX, OX, IY, OY), (-OX, -IX, -IY, IY), (IX, OX, -IY, IY)]
    for x0, x1, y0, y1 in wings:
        h.box("paint", x0, x1, y0, y1, SK, W, top=False)
        hip(h, x0, x1, y0, y1, ZE, ZR, over=OV)

    # ---- the rotunda geometry first (the facade skips its footprint) -----------------------------------------------------------------------
    c = (-8.0, IY + 6.0); RR = 15.0; NF = 16
    rotx = (c[0] - RR - 1.0, c[0] + RR + 1.0)
    pav = [-50.0, 55.0]                                    # two gabled cross-pavilions on the bay face
    pskip = [(p - 7.6, p + 7.6) for p in pav]
    skipN = [rotx] + pskip

    # ---- facades ----------------------------------------------------------------------------------------------------------------------------
    segsN = _ct_facade(h, "y", OY, 1, -OX, OX, 6.2, skip=skipN, prox=0.3)                # bay face: the hero detail
    _ct_facade(h, "x", OX, 1, -OY, OY, 8.4, mull=False, prox=0.3)                          # east end
    _ct_facade(h, "x", -OX, -1, -OY, OY, 8.4, mull=False, prox=0.3)                        # west end
    _ct_facade(h, "y", -OY, -1, -OX, OX, 7.6, mull=False, pil=False, bands=False, prox=0.3)           # far face (rarely seen)

    # ---- ground-floor veranda along the bay face ---------------------------------------------------------------------------------------------
    for s0, s1 in segsN:
        h.box("paint", s0, s1, OY + 0.3, OY + 3.7, 4.55, 4.9)                           # roof slab
        h.box("terracotta", s0, s1, OY + 3.7, OY + 3.95, 4.9, 5.1, top=False)         # hint of a red fascia
        n = max(1, int(round((s1 - s0) / 5.0))); w = (s1 - s0) / n
        for i in range(n + 1):
            x = s0 + i * w; h.box("paint", x - 0.17, x + 0.17, OY + 3.5, OY + 3.84, 0.0, 4.55)
        h.beam("paint", (s0, OY + 3.65, 1.15), (s1, OY + 3.65, 1.15), 0.09)               # rail
        h.beam("paint", (s0, OY + 3.65, 0.35), (s1, OY + 3.65, 0.35), 0.07)               # bottom rail
        # balustrade pickets between the posts and a spandrel bracket under the roof slab at each post (the long white veranda of the real hotel)
        ci = ((s0 + s1) / 2, OY + 2.0, 2.0)
        for i in range(n):
            xa = s0 + i * w
            for j in range(int((w - 0.7) / 0.42)):
                x = xa + 0.45 + j * 0.42
                _ct_out(h, "paint", [(x - 0.035, OY + 3.66, 0.4), (x + 0.035, OY + 3.66, 0.4), (x + 0.035, OY + 3.66, 1.12), (x - 0.035, OY + 3.66, 1.12)], ci)
            for sg in (1, -1):
                xp = xa if sg > 0 else xa + w
                _ct_out(h, "paint", [(xp + sg * 0.17, OY + 3.5, 4.55), (xp + sg * 0.95, OY + 3.5, 4.55), (xp + sg * 0.17, OY + 3.5, 3.55)], ci)
            _ct_out(h, "paint", [(xa + 0.2, OY + 3.5, 4.55), (xa + w - 0.2, OY + 3.5, 4.55), (xa + w - 0.2, OY + 3.5, 4.4), (xa + 0.2, OY + 3.5, 4.4)], ci)

    # ---- two gabled cross-pavilions ----------------------------------------------------------------------------------------------------------
    for p in pav:
        h.box("paint", p - 7, p + 7, 34.0, OY + 3.0, SK, ZE - 0.1, top=False)
        gable(h, p - 7, p + 7, 34.0, OY + 3.0, ZE, ZR + 3.2, along="y", wall="paint", over=OV)
        ye = OY + 3.0 + OV / 3 + 0.04
        oc = [(p + 1.05 * math.cos(math.pi / 4 * k), ye, ZE + 2.4 + 1.05 * math.sin(math.pi / 4 * k)) for k in range(8)]
        h.poly("window", oc[::-1])
        _ct_facade(h, "y", OY + 3.0, 1, p - 7, p + 7, 7.0, mull=True, prox=0.3)
        for sx in (-1, 1):
            _ct_facade(h, "x", p + sx * 7.0, sx, 36.5, OY + 3.0, 6.0, mull=False, pil=False, bands=False, prox=0.3)
        # shingle courses on the two gable slopes
        for k in range(1, 7):
            f = k / 7.0; z = ZE + (ZR + 3.2 - ZE) * f
            for sg in (-1, 1):
                xx = p + sg * (7.0 + OV) * (1 - f)
                _ct_rib(h, (xx, 34.0 + 2.0, z + 0.0), (xx, OY + 3.0 + OV / 3 - 0.2, z), w=0.09, ht=0.1)

    # ---- roofs: ridge caps, shingle courses, dormers, chimneys ---------------------------------------------------------------------------------
    # (ridge centre, outward unit vector, ridge half length, wing)
    roofs = [((0.0, 33.0), (0.0, 1.0), 86.0, "N"), ((0.0, -33.0), (0.0, -1.0), 86.0, "S"), ((-86.0, 0.0), (-1.0, 0.0), 15.0, "W"), ((86.0, 0.0), (1.0, 0.0), 15.0, "E")]
    for (rx, ry), (ux, uy), half, nm in roofs:
        # ridge cap along the ridge line
        ex, ey = -uy, ux
        h.beam("terracotta", (rx - ex * half, ry - ey * half, ZR + 0.12), (rx + ex * half, ry + ey * half, ZR + 0.12), 0.2)
        # shingle courses on the outer slope
        nc = 15 if nm in "NS" else 9
        for kk in range(1, nc + 1):
            f = kk / (nc + 1.0); d = HW * (1.0 - f); z = ZE + (ZR - ZE) * f
            hl = half + (HW - d) - 0.5
            a = (rx - ex * hl + ux * d, ry - ey * hl + uy * d, z)
            b = (rx + ex * hl + ux * d, ry + ey * hl + uy * d, z)
            _ct_rib(h, a, b, "terracotta", w=0.09, ht=0.1)
        # dormers on the outer slope
        fr = (rx, ry, ux, uy)
        if nm in "NS":
            step = 9.0 if nm == "N" else 13.5
            tt = -81.0
            while tt <= 81.0:
                xs = -tt if nm == "N" else tt
                if not any(a - 2.0 < xs < b + 2.0 for a, b in skipN) or nm == "S":
                    _ct_dormer(h, fr, tt, ZR, K, 6.9)
                tt += step
        else:
            for tt in (-10.5, 0.0, 10.5):
                _ct_dormer(h, fr, tt, ZR, K, 6.9)
    # chimneys along the ridges (on the courtyard side of the ridge so they stand against the sky from the bay)
    for x in (-72.0, -34.0, 28.0, 74.0):
        _ct_chimney(h, x, 33.0, 19.0, 25.2)
    for x in (-60.0, 20.0, 66.0):
        _ct_chimney(h, x, -33.0, 19.0, 24.6)
    for y in (-8.0, 8.0):
        _ct_chimney(h, -86.0, y, 19.0, 24.3, cx_rot=math.pi / 2); _ct_chimney(h, 86.0, y, 19.0, 24.3, cx_rot=math.pi / 2)

    # ---- Crown Room: full-height round tower, red cone, lantern ----------------------------------------------------------------------------------
    drum = ngon(c[0], c[1], RR, NF)
    h.prism("paint", drum, SK, 24.0, top=False)
    # facets: windows on three floors and a tall upper stage between pilasters; belt bands
    for kf in range(NF):
        a0 = 2 * math.pi * kf / NF; a1 = 2 * math.pi * (kf + 1) / NF
        A = (c[0] + RR * math.cos(a0), c[1] + RR * math.sin(a0)); B = (c[0] + RR * math.cos(a1), c[1] + RR * math.sin(a1))
        am = (a0 + a1) / 2; nx, ny = math.cos(am), math.sin(am)
        if ny < -0.45: continue                                # the courtyard side is not seen
        L = lambda u, z, d: (A[0] + (B[0] - A[0]) * u + nx * d, A[1] + (B[1] - A[1]) * u + ny * d, z)
        for (z0, z1) in ((1.15, 3.8), (6.0, 8.6), (11.0, 13.6), (16.2, 21.4)):
            for (u0, u1) in ((0.2, 0.46), (0.54, 0.8)):
                h.poly("darkglass" if _ctr.random() < 0.1 else "window", [L(u0, z0, 0.05), L(u1, z0, 0.05), L(u1, z1, 0.05), L(u0, z1, 0.05)])
        # arched heads on the tall stage windows (small gables read as the Victorian trim)
        for (u0, u1) in ((0.2, 0.46), (0.54, 0.8)):
            h.poly("paint", [L(u0 - 0.02, 21.4, 0.06), L(u1 + 0.02, 21.4, 0.06), L((u0 + u1) / 2, 22.6, 0.06)])
    for kf in range(NF):                                       # pilasters on the facet joints
        a0 = 2 * math.pi * kf / NF
        if math.sin(a0) < -0.5: continue
        h.obox("paint", c[0] + (RR + 0.1) * math.cos(a0), c[1] + (RR + 0.1) * math.sin(a0), a0, 0.3, 0.3, 0.95, 22.5)
    for (z0, z1, r) in ((4.9, 5.35, RR + 0.35), (9.9, 10.35, RR + 0.35), (14.3, 15.0, RR + 0.55), (22.7, 24.0, RR + 0.9)):
        h.prism("paint", ngon(c[0], c[1], r, NF), z0, z1, top=False)
    h.pyramid("terracotta", ngon(c[0], c[1], RR + 1.5, NF), 24.0, 40.0, c)
    for z in (26.0, 28.0, 30.0, 32.0, 34.0, 36.0, 38.0):    # course beads round the cone
        r = (RR + 1.5) * (40.0 - z) / 16.0 + 0.1
        h.prism("terracotta", ngon(c[0], c[1], r, NF), z, z + 0.3, top=False)
    # eight gablets on the cone
    for kk in range(8):
        ang = math.pi * 2 * kk / 8 + math.pi / 8
        if math.sin(ang) < -0.6: continue
        _ct_dormer(h, (c[0], c[1], math.cos(ang), math.sin(ang)), 0.0, 40.0, 1.0, 11.0, hw=1.1, hwall=2.0, rise=1.3)
    # lantern, little cone, finial
    h.prism("paint", ngon(c[0], c[1], 1.5, 8), 38.6, 41.6, top=False)
    for kf in range(8):
        a0 = 2 * math.pi * (kf + 0.5) / 8
        h.poly("window", [(c[0] + 1.52 * math.cos(a0 - .22), c[1] + 1.52 * math.sin(a0 - .22), 39.2), (c[0] + 1.52 * math.cos(a0 + .22), c[1] + 1.52 * math.sin(a0 + .22), 39.2),
                          (c[0] + 1.52 * math.cos(a0 + .22), c[1] + 1.52 * math.sin(a0 + .22), 41.0), (c[0] + 1.52 * math.cos(a0 - .22), c[1] + 1.52 * math.sin(a0 - .22), 41.0)])
    h.prism("paint", ngon(c[0], c[1], 1.9, 8), 41.6, 41.95, top=False)
    h.pyramid("terracotta", ngon(c[0], c[1], 1.9, 8), 41.95, 44.6, c)
    h.beam("metal", (c[0], c[1], 44.6), (c[0], c[1], 47.0), 0.1)
    # flag
    h.poly("fabric", [(c[0], c[1], 46.9), (c[0] + 2.2, c[1] + 0.1, 46.5), (c[0], c[1], 46.1)])
    h.poly("fabric", [(c[0], c[1], 46.9), (c[0], c[1], 46.1), (c[0] + 2.2, c[1] + 0.1, 46.5)])

    # ---- corner turrets, full height --------------------------------------------------------------------------------------------------------------
    for sx in (-1, 1):
        for sy in (-1, 1):
            p = (sx * (OX - 4.8), sy * (OY - 4.8)); R5 = 5.0; N8 = 8
            h.prism("paint", ngon(p[0], p[1], R5, N8), SK, 24.0, top=False)
            for kf in range(N8):
                a0 = 2 * math.pi * kf / N8; a1 = 2 * math.pi * (kf + 1) / N8; am = (a0 + a1) / 2
                if math.cos(am) * sx + math.sin(am) * sy < 0.1: continue
                A = (p[0] + R5 * math.cos(a0), p[1] + R5 * math.sin(a0)); B = (p[0] + R5 * math.cos(a1), p[1] + R5 * math.sin(a1)); nx, ny = math.cos(am), math.sin(am)
                L = lambda u, z, d: (A[0] + (B[0] - A[0]) * u + nx * d, A[1] + (B[1] - A[1]) * u + ny * d, z)
                for (z0, z1) in ((1.15, 3.8), (6.0, 8.6), (11.0, 13.6), (16.3, 21.6)):
                    h.poly("window", [L(0.28, z0, 0.05), L(0.72, z0, 0.05), L(0.72, z1, 0.05), L(0.28, z1, 0.05)])
            for (z0, z1, r) in ((4.9, 5.3, R5 + 0.3), (9.9, 10.3, R5 + 0.3), (14.3, 14.9, R5 + 0.45), (22.5, 24.0, R5 + 0.8)):
                h.prism("paint", ngon(p[0], p[1], r, N8), z0, z1, top=False)
            h.pyramid("terracotta", ngon(p[0], p[1], R5 + 1.1, N8), 24.0, 34.0, p)
            for z in (27.0, 30.0):
                h.prism("terracotta", ngon(p[0], p[1], (R5 + 1.1) * (34.0 - z) / 10.0 + 0.08, N8), z, z + 0.28, top=False)
            h.beam("metal", (p[0], p[1], 34.0), (p[0], p[1], 36.5), 0.09)

coronado_hotel_del()
