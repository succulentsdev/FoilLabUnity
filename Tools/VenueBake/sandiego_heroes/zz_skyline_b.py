# zz_skyline_b.py: bespoke Marina-district front-row condo towers (replaces the generic condo_cluster / _di_stepped / _eb_tower versions). Prefix _zzB_.
# Positions, keep-outs and heights are the current bake's (heading 90: x east, y north; rings are metres from the hero anchor = footprint bbox centre).
# Water-facing (W / SW / S) walls get the detail: balcony slabs + glass rails + party-wall fins at every floor; hidden (N / E) walls are plain shaft.
_REPLACE = ("Park Place", "Meridian Condominiums", "Horizons Tower North", "Horizons Tower South", "Downtown Stepped Tower", "Pinnacle Tower I", "Pinnacle Tower II")
heroes[:] = [h for h in heroes if h.name not in _REPLACE]

def _zzB_off(ring, d):
    ring = ccw(ring); n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nr(a, b):
            l = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0
            return ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        n1, n2 = nr(p0, p1), nr(p1, p2)
        k = d / max(0.35, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _zzB_edges(ring):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy)
        if L < 1e-6: continue
        out.append((a, b, (dy / L, -dx / L), (dx / L, dy / L), L))
    return out

def _zzB_vis(n): return n[0] * -0.74 + n[1] * -0.67 > -0.15   # faces the bay (west / south-west / south)

def _zzB_chamfer(ring, c):
    ring = ccw(ring); n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        l1 = math.hypot(p1[0] - p0[0], p1[1] - p0[1]); l2 = math.hypot(p2[0] - p1[0], p2[1] - p1[1]); k1 = min(c, l1 * 0.3); k2 = min(c, l2 * 0.3)
        out.append((p1[0] + (p0[0] - p1[0]) / l1 * k1, p1[1] + (p0[1] - p1[1]) / l1 * k1))
        out.append((p1[0] + (p2[0] - p1[0]) / l2 * k2, p1[1] + (p2[1] - p1[1]) / l2 * k2))
    return out

def _zzB_pr(h, g, a, b, n, d0, d1, z0, z1, top=True):
    """A box along edge a-b (unit normal n) from offset d0 to d1."""
    h.prism(g, [(a[0] + n[0] * d0, a[1] + n[1] * d0), (b[0] + n[0] * d0, b[1] + n[1] * d0), (b[0] + n[0] * d1, b[1] + n[1] * d1), (a[0] + n[0] * d1, a[1] + n[1] * d1)], z0, z1, top)

def _zzB_balc(h, ring, z0, z1, fl, d, pad, slab_g="paint", rail_g="darkglass", fin_sp=0.0, fin_g="paint", minlen=4.0, rail=1.0, th=0.3):
    """Poured balcony slab + glass rail at every floor, optional full-height party-wall fins, on the bay-facing edges."""
    for a, b, n, u, L in _zzB_edges(ring):
        if not _zzB_vis(n) or L < minlen: continue
        a2 = (a[0] + u[0] * pad, a[1] + u[1] * pad); b2 = (b[0] - u[0] * pad, b[1] - u[1] * pad)
        z = z0
        while z + fl <= z1 + 0.01:
            _zzB_pr(h, slab_g, a2, b2, n, -0.05, d, z, z + th)
            if rail > 0: _zzB_pr(h, rail_g, a2, b2, n, d - 0.1, d, z + th, z + th + rail, top=False)
            z += fl
        if fin_sp > 0:
            cnt = max(1, int((L - 2 * pad) / fin_sp)); step = (L - 2 * pad) / cnt
            for j in range(cnt + 1):
                s = pad + j * step; p = (a[0] + u[0] * s, a[1] + u[1] * s)
                _zzB_pr(h, fin_g, (p[0] - u[0] * 0.1, p[1] - u[1] * 0.1), (p[0] + u[0] * 0.1, p[1] + u[1] * 0.1), n, -0.05, d, z0, min(z1, z), True)

def _zzB_slots(h, ring, z0, z1, fl, pad=2.0, hgt=1.3, minlen=6.0):
    """Dark garage-opening bands (one per level) on the bay-facing edges of a podium."""
    for a, b, n, u, L in _zzB_edges(ring):
        if not _zzB_vis(n) or L < minlen: continue
        a2 = (a[0] + u[0] * pad, a[1] + u[1] * pad); b2 = (b[0] - u[0] * pad, b[1] - u[1] * pad); z = z0
        while z + hgt < z1:
            _zzB_pr(h, "darkglass", a2, b2, n, 0.0, 0.08, z, z + hgt, top=False); z += fl

def _zzB_ringslabs(h, g, ring, z0, z1, fl, th, d):
    z = z0
    while z < z1 - 0.2:
        h.prism(g, _zzB_off(ring, d), z, z + th, top=False); z += fl

def _zzB_piers(h, g, ring, z0, z1, sp, w, d, minlen=5.0):
    for a, b, n, u, L in _zzB_edges(ring):
        if not _zzB_vis(n) or L < minlen: continue
        cnt = max(1, int(L / sp)); step = L / cnt
        for j in range(cnt + 1):
            s = min(max(j * step, w), L - w); p = (a[0] + u[0] * s, a[1] + u[1] * s)
            _zzB_pr(h, g, (p[0] - u[0] * w / 2, p[1] - u[1] * w / 2), (p[0] + u[0] * w / 2, p[1] + u[1] * w / 2), n, -0.05, d, z0, z1)

def _zzB_loft(h, g, r0, z0, r1, z1):
    r0 = ccw(r0); r1 = ccw(r1)
    for i in range(len(r0)):
        j = (i + 1) % len(r0)
        h.quad(g, (r0[i][0], r0[i][1], z0), (r0[j][0], r0[j][1], z0), (r1[j][0], r1[j][1], z1), (r1[i][0], r1[i][1], z1))

def _zzB_hip(h, ring, z0, rise, g="terracotta", top_k=0.2, ov=0.8):
    base = _zzB_off(ring, ov); c = centroid(base)
    h.prism("stucco", base, z0, z0 + 0.6, top=False)
    _zzB_loft(h, g, base, z0 + 0.6, scale(base, top_k, c), z0 + 0.6 + rise)
    h.cap(g, scale(base, top_k, c), z0 + 0.6 + rise, True)
    return c, z0 + 0.6 + rise

def _zzB_posts(h, ring, z0, z1, r=0.28, g="metal", beams=True):
    ring = ccw(ring)
    for p in ring: h.box(g, p[0] - r, p[0] + r, p[1] - r, p[1] + r, z0, z1)
    if beams:
        for i in range(len(ring)):
            a, b = ring[i], ring[(i + 1) % len(ring)]
            h.beam(g, (a[0], a[1], z1 - 0.2), (b[0], b[1], z1 - 0.2), 0.18)

def _zzB_rooftop(h, x, y, hx, hy, z, hh, g="concrete"):
    h.box(g, x - hx, x + hx, y - hy, y + hy, z, z + hh)

def _zzB_base(h, ring, pod, wd=0.8, sp=4.6):
    """Dark glazed lobby storey with stone pilasters on the bay faces and a stone cornice."""
    h.prism("darkglass", ring, SK, pod, top=False)
    _zzB_piers(h, "stone", ring, 0.0, pod, sp, wd, 0.4)
    h.prism("stone", _zzB_off(ring, 0.5), pod, pod + 0.8, top=False)

# =================================================================================================================================================
# Park Place (700 W Harbor Dr, 2004, 30 floors): cream precast condo tower on a skewed plan, full-width balconies on the bay faces, two setbacks and an open pergola crown.
def _zzB_park_place():
    h = Hero("Park Place", 32.71185111370592, -117.16952428439588, 90.0, 23.55, 23.55)
    ring = ccw([(-27.5, -4.2), (1.6, 25.9), (10.1, 17.9), (10.1, 8.4), (13.1, 7.4), (13.6, 4.3), (8.6, -0.2), (11.1, -3.2), (0.1, -15.2), (-9.5, -15.2), (-11.5, -13.2), (-20.0, -12.7)])
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]; cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    ring = [(x - cx, y - cy) for x, y in ring]; c = centroid(ring)
    pod = 6.0; fl = 3.05
    _zzB_base(h, ring, pod)
    z1 = 68.0
    h.prism("precast", ring, pod + 0.8, z1, top=False)
    _zzB_balc(h, ring, pod + 1.2, z1 - 1.0, fl, 1.5, 1.0, fin_sp=4.5, minlen=4.5)
    h.prism("stone", _zzB_off(ring, 0.5), z1 - 0.3, z1 + 0.5, top=False); h.cap("roof", ring, z1 + 0.5, True)
    r2 = scale(ring, 0.86, c); z2 = 78.0                                            # first setback
    h.prism("precast", r2, z1, z2, top=False)
    _zzB_balc(h, r2, z1 + 0.5, z2 - 1.0, fl, 1.3, 1.0, fin_sp=4.5, minlen=4.5)
    h.prism("stone", _zzB_off(r2, 0.45), z2 - 0.3, z2 + 0.5, top=False); h.cap("roof", r2, z2 + 0.5, True)
    r3 = scale(ring, 0.70, c); z3 = 88.0                                            # second setback: penthouse tier
    h.prism("precast", r3, z2, z3, top=False)
    h.prism("darkglass", _zzB_off(r3, 0.08), z2 + 3.0, z3 - 1.0, top=False)
    _zzB_ringslabs(h, "paint", r3, z2 + 0.5, z3, fl, 0.3, 0.9)
    h.prism("stone", _zzB_off(r3, 0.45), z3 - 0.3, z3 + 0.4, top=False); h.cap("roof", r3, z3 + 0.4, True)
    r4 = scale(r3, 0.9, c); _zzB_posts(h, r4, z3 + 0.4, z3 + 4.9)                    # open pergola frame crown
    for i in range(-3, 4): h.beam("metal", (c[0] - 12 + 0.0, c[1] + i * 2.0, z3 + 4.7), (c[0] + 12, c[1] + i * 2.0, z3 + 4.7), 0.1)
    _zzB_rooftop(h, c[0] + 4, c[1] - 6, 2.0, 1.5, z3 + 0.4, 2.2)
    return h

# Meridian Condominiums (700 Front St, 1985, 28 floors, 114 m): cream stepped wedge whose sawtooth bay face steps down to the SW, balcony at every notch, on a 33 m garage podium.
def _zzB_meridian():
    h = Hero("Meridian Condominiums", 32.7131885723121, -117.16515274408104, 90.0, 33.35, 34.1)
    raw = [(-22.8, 5.7), (27.4, 5.2), (27.4, 0.7), (32.9, 0.7), (32.4, -50.0), (27.4, -50.0), (27.4, -56.5), (20.4, -56.5), (20.4, -50.5), (14.8, -50.5), (14.8, -45.0), (8.8, -45.0),
           (8.3, -38.5), (2.8, -38.5), (2.8, -32.5), (-3.2, -32.5), (-3.2, -26.4), (-9.2, -26.4), (-9.2, -20.4), (-15.3, -20.4), (-15.3, -13.9), (-22.3, -13.9), (-22.3, -7.4),
           (-27.8, -7.4), (-27.8, -2.3), (-22.3, -2.3)]
    xs = [p[0] for p in raw]; ys = [p[1] for p in raw]; cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    ring = ccw([(x - cx, y - cy) for x, y in raw])
    pr = [(-28.8, -6.9), (32.9, -6.9), (32.4, -81.1), (28.9, -81.1), (28.9, -85.7), (-24.3, -85.7), (-24.3, -80.1), (-28.8, -80.1)]
    pr = _zzB_off(ccw([(x - cx, y - cy) for x, y in pr]), -0.4); ph = 33.0
    h.prism("precast", pr, SK, ph, top_g="roof")                                     # garage podium: concrete floor edges every level, parapet
    _zzB_ringslabs(h, "concrete", pr, 1.0, ph - 1.0, 3.3, 0.35, 0.18)
    h.prism("darkglass", _zzB_off(pr, 0.05), SK, 3.0, top=False); _zzB_slots(h, pr, 4.5, ph - 1.5, 3.3)
    h.prism("stone", _zzB_off(pr, 0.4), ph - 0.9, ph + 0.5, top=False)
    fl = 3.55; hs = 105.0
    h.prism("darkglass", ring, SK, ph + 0.5, top=False)                               # tower shaft rises out of the garage roof
    h.prism("precast", ring, ph + 0.5, hs, top=False)
    h.prism("precast", ring, ph - 1.0, ph + 0.5, top=False)
    _zzB_balc(h, ring, ph + 1.0, hs - 1.0, fl, 1.6, 0.8, fin_sp=0.0, minlen=4.5, th=0.32)
    h.prism("stone", _zzB_off(ring, 0.5), hs - 0.4, hs + 0.6, top=False); h.cap("roof", ring, hs + 0.6, True)
    # crown: shorter penthouse band stepped back toward the north strip, then mechanical boxes and a trellis frame
    top = ccw(rect(25.0, 7.0, -6.0, 0.0)); tz = 114.0
    h.prism("precast", top, hs + 0.6, tz, top=False); h.prism("darkglass", _zzB_off(top, 0.06), hs + 3.0, tz - 1.0, top=False)
    h.prism("stone", _zzB_off(top, 0.45), tz - 0.3, tz + 0.4, top=False); h.cap("roof", top, tz + 0.4, True)
    for x in (-24.0, -14.0, -4.0, 6.0, 16.0): h.box("metal", x - 0.25, x + 0.25, -5.0, -4.5, tz + 0.4, tz + 4.5); h.box("metal", x - 0.25, x + 0.25, 5.0, 5.5, tz + 0.4, tz + 4.5)
    h.beam("metal", (-24.0, -4.75, tz + 4.4), (16.0, -4.75, tz + 4.4), 0.15); h.beam("metal", (-24.0, 5.25, tz + 4.4), (16.0, 5.25, tz + 4.4), 0.15)
    _zzB_rooftop(h, -12.0, 0.0, 6.0, 3.0, tz + 0.4, 6.5); _zzB_rooftop(h, 10.0, 0.0, 3.0, 2.5, tz + 0.4, 4.0)
    return h

# Horizons North / South (555 Front St, Mediterranean-style twin condo towers): ochre-cream punched-window shafts, recessed dark corner loggias, stone banding,
# a setback lantern tier under a terracotta hip roof with a finial.
def _zzB_horizons(name, lat, lon, ringraw, kx, ky, H=88.0):
    h = Hero(name, lat, lon, 90.0, kx, ky)
    xs = [p[0] for p in ringraw]; ys = [p[1] for p in ringraw]; cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    ring = ccw([(x - cx, y - cy) for x, y in ringraw]); c = centroid(ring)
    pod = 9.0; fl = 3.0; hs = 74.0
    h.prism("darkglass", ring, SK, pod, top=False)                                      # arched entry level: stone pilasters
    _zzB_piers(h, "stone", ring, 0.0, pod - 1.0, 4.0, 1.1, 0.5, minlen=6.0)
    h.prism("stone", _zzB_off(ring, 0.7), pod - 1.0, pod + 0.4, top=False)
    h.prism("precast", ring, pod + 0.4, hs, top=False)
    _zzB_ringslabs(h, "stone", ring, pod + 0.4 + fl * 3, hs, fl * 5, 0.5, 0.35)       # stone banding every five floors
    for a, b, n, u, L in _zzB_edges(ring):                                             # shallow Juliet balconies in the centre bays of bay-facing walls
        if not _zzB_vis(n): continue
        mid = (a[0] + u[0] * L / 2, a[1] + u[1] * L / 2)
        for k in (-1, 0, 1):
            p = (mid[0] + u[0] * k * 6.0, mid[1] + u[1] * k * 6.0); z = pod + 2.0
            while z + fl < hs - 1.0:
                _zzB_pr(h, "paint", (p[0] - u[0] * 1.6, p[1] - u[1] * 1.6), (p[0] + u[0] * 1.6, p[1] + u[1] * 1.6), n, -0.05, 0.9, z, z + 0.25)
                _zzB_pr(h, "darkglass", (p[0] - u[0] * 1.6, p[1] - u[1] * 1.6), (p[0] + u[0] * 1.6, p[1] + u[1] * 1.6), n, 0.8, 0.9, z + 0.25, z + 1.2, top=False)
                z += fl
    ed = _zzB_edges(ring)
    for a, b, n, u, L in ed:                                                           # dark recessed corner loggia strips on bay-facing corners
        if not _zzB_vis(n): continue
        for p, s in ((a, 1), (b, -1)):
            q = (p[0] + u[0] * s * 3.0, p[1] + u[1] * s * 3.0)
            _zzB_pr(h, "darkglass", p if s > 0 else q, q if s > 0 else p, n, 0.08, 0.1, pod + 1.0, hs - 1.0, top=False)
    h.prism("stone", _zzB_off(ring, 0.8), hs - 0.6, hs + 0.6, top=False); h.cap("roof", ring, hs + 0.6, True)
    r2 = scale(ring, 0.78, c); z2 = hs + 0.6 + 8.0                                      # lantern tier
    h.prism("stucco", r2, hs + 0.6, z2, top=False); h.prism("darkglass", _zzB_off(r2, 0.07), hs + 3.0, z2 - 1.6, top=False)
    _zzB_piers(h, "stone", r2, hs + 3.0, z2 - 1.6, 3.4, 0.6, 0.18, minlen=3.0)
    ap, za = _zzB_hip(h, r2, z2, 7.0)
    h.box("stucco", ap[0] - 1.1, ap[0] + 1.1, ap[1] - 1.1, ap[1] + 1.1, za, za + 2.6)
    h.pyramid("terracotta", rect(1.4, 1.4, ap[0], ap[1]), za + 2.6, za + 4.2, ap)
    h.beam("metal", (ap[0], ap[1], za + 4.2), (ap[0], ap[1], za + 6.0), 0.07)
    return h

# Downtown Stepped Tower: identified as the Pinnacle Marina Tower (550 Front St, 36 floors, ~139 m, cream precast stepped crown) by height, position and the 74/110/129/139 m
# step profile; precast balcony base, glass upper tiers, each step capped with a terrace parapet, glass lantern + antenna on top.
def _zzB_stepped():
    tiers = [(74.0, [(-18.2, -21.3), (17.9, -21.3), (17.9, 18.9), (-18.2, 18.9)]),
             (110.0, [(-9.2, 15.9), (9.4, 15.9), (9.4, 10.8), (11.9, 7.8), (11.9, 3.3), (15.9, 3.3), (15.9, -3.7), (13.9, -3.7), (13.9, -18.3), (11.9, -21.3), (-12.2, -21.3), (-14.2, -18.3), (-14.2, -3.2), (-16.2, -3.2), (-16.2, 3.3), (-12.2, 3.3), (-10.7, 7.8), (-9.2, 11.3)]),
             (129.0, [(-6.7, 10.8), (10.4, 10.8), (11.9, 7.8), (11.9, -19.8), (-12.2, -19.8), (-12.2, 7.8), (-10.7, 7.8)]),
             (132.0, [(-6.7, 10.8), (6.4, 10.8), (6.4, -17.8), (-6.2, -18.3)]),
             (136.0, [(-6.7, 10.8), (6.4, 10.8), (6.4, -6.7), (-6.2, -6.7)]),
             (139.0, [(-6.7, 10.8), (6.4, 10.8), (6.4, 4.3), (-6.2, 4.8)])]
    allp = [p for _, r in tiers for p in r]; xs = [p[0] for p in allp]; ys = [p[1] for p in allp]; cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    h = Hero("Downtown Stepped Tower", 32.711139208140736, -117.16527860324861, 90.0, 22.05, 24.1)
    z0 = SK; fl = 3.5
    for i, (H, r) in enumerate(tiers):
        r = ccw([(x - cx, y - cy) for x, y in r])
        gb = "precast" if H <= 74.0 else "glass"
        if i == 0:
            h.prism("darkglass", r, SK, 10.0, top=False); _zzB_piers(h, "stone", r, 0.0, 9.0, 4.5, 1.0, 0.5, minlen=5.0)
            h.prism("stone", _zzB_off(r, 0.7), 9.0, 10.0, top=False); za = 10.0
        else: za = z0
        top = H - 1.2
        h.prism("precast" if gb == "precast" else "glass", r, za if i else za, top, top=False)
        if gb == "precast": _zzB_balc(h, r, za + 1.0, top - 0.5, fl, 1.5, 1.2, fin_sp=4.8, minlen=6.0)
        else:
            _zzB_ringslabs(h, "paint", r, za + 1.0, top, fl * 2, 0.3, 0.12)
            _zzB_piers(h, "metal", r, za, top, 3.2, 0.25, 0.12, minlen=4.0)
        h.prism("stone", _zzB_off(r, 0.55), top, H, top=False); h.cap("roof", r, H, True)
        z0 = H
    last = ccw([(x - cx, y - cy) for x, y in tiers[-1][1]]); c = centroid(last)
    inner = scale(last, 0.6, c)                                                          # glass lantern + antenna
    h.prism("glass", inner, 139.0, 144.0, top=False); _zzB_posts(h, inner, 139.0, 144.0, r=0.3, g="metal"); h.cap("roof", inner, 144.0, True)
    _zzB_rooftop(h, c[0], c[1], 1.5, 1.2, 144.0, 1.6)
    h.beam("metal", (c[0], c[1], 145.6), (c[0], c[1], 149.0), 0.12)
    return h

# Pinnacle Tower I and II (Island Ave, ~30-floor white precast + blue-grey glass condo slabs): chamfered plan, glass bays between white balcony slabs, projecting
# white fins on the bay face, a screen-wall crown with corner posts. Real identity uncertain (Pinnacle Museum / Marina family): plausible design.
def _zzB_pinnacle(name, lat, lon, ringraw, kx, ky, H, pod_ring=None, pod_h=0.0):
    h = Hero(name, lat, lon, 90.0, kx, ky)
    xs = [p[0] for p in ringraw]; ys = [p[1] for p in ringraw]; cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    ring = _zzB_chamfer([(x - cx, y - cy) for x, y in ringraw], 2.2); c = centroid(ring)
    pod = 7.0; fl = 3.0; hs = H - 7.0
    if pod_ring:
        pr = ccw(pod_ring); h.prism("precast", pr, SK, pod_h, top_g="roof"); _zzB_ringslabs(h, "concrete", pr, 1.0, pod_h - 1.0, 3.5, 0.3, 0.15)
        h.prism("stone", _zzB_off(pr, 0.3), pod_h - 0.6, pod_h + 0.3, top=False); _zzB_slots(h, pr, 4.0, pod_h - 1.0, 3.5)
    h.prism("darkglass", ring, SK, pod, top=False); _zzB_piers(h, "paint", ring, 0.0, pod - 0.8, 4.4, 0.7, 0.4, minlen=5.0)
    h.prism("paint", _zzB_off(ring, 0.5), pod - 0.8, pod + 0.2, top=False)
    h.prism("glass", ring, pod + 0.2, hs, top=False)
    _zzB_ringslabs(h, "paint", ring, pod + 1.0, hs, fl, 0.28, 0.25)                      # white slab edge each floor, wrapping the building
    _zzB_balc(h, ring, pod + 1.0, hs - 1.0, fl * 2, 1.4, 3.0, slab_g="paint", rail_g="darkglass", fin_sp=0.0, minlen=8.0, rail=1.0)
    _zzB_piers(h, "paint", ring, pod + 0.2, hs, 5.0, 0.35, 0.3, minlen=8.0)
    h.prism("paint", _zzB_off(ring, 0.7), hs - 0.6, hs + 0.5, top=False); h.cap("roof", ring, hs + 0.5, True)
    r2 = scale(ring, 0.9, c)                                                             # crown: white screen wall with openings and corner posts
    h.prism("paint", r2, hs + 0.5, hs + 3.2, top=False)
    for a, b, n, u, L in _zzB_edges(r2):
        if L < 6.0: continue
        for k in range(int(L // 4.5)):
            p = (a[0] + u[0] * (2.5 + k * 4.5), a[1] + u[1] * (2.5 + k * 4.5))
            if (2.5 + k * 4.5) + 1.2 > L: break
            _zzB_pr(h, "darkglass", (p[0] - u[0] * 1.2, p[1] - u[1] * 1.2), (p[0] + u[0] * 1.2, p[1] + u[1] * 1.2), n, 0.0, 0.08, hs + 0.9, hs + 2.9, top=False)
    h.prism("paint", _zzB_off(r2, 0.2), hs + 3.2, hs + 3.7, top=False); h.cap("roof", r2, hs + 3.7, True)
    for p in r2: h.box("paint", p[0] * 0.97 - 0.45, p[0] * 0.97 + 0.45, p[1] * 0.97 - 0.45, p[1] * 0.97 + 0.45, hs + 3.7, hs + 6.0)
    _zzB_rooftop(h, c[0], c[1], 3.0, 2.5, hs + 3.7, 2.2)
    return h

_zzB_park_place()
_zzB_meridian()
_zzB_horizons("Horizons Tower North", 32.71113, -117.16441, [(-13.3, -13.3), (-13.3, 13.3), (13.3, 13.3), (13.3, -13.3)], 16.3, 16.3)
_zzB_horizons("Horizons Tower South", 32.710712, -117.16405839675927, [(-12.4, 15.8), (11.7, 16.3), (12.7, -15.8), (-11.9, -16.3)], 15.55, 19.3)
_zzB_stepped()
_zzB_pinnacle("Pinnacle Tower II", 32.715453100678396, -117.15442, [(-10.5, 16.2), (11.0, 16.2), (10.5, -16.4), (-11.0, -15.9)], 14.0, 19.3, 101.0)
_zzB_pinnacle("Pinnacle Tower I", 32.714937, -117.154137, [(-16.0, -12.5), (16.0, -12.5), (16.0, 12.5), (-16.0, 12.5)], 18.5, 15.0, 103.0,
              pod_ring=[(17.6, 14.8), (-17.8, 14.3), (-17.8, -13.3), (18.1, -13.3)], pod_h=15.0)
