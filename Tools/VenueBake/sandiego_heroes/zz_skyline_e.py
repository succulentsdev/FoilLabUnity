# zz_skyline_e.py: bespoke East Village / Ballpark / Cortez Hill towers replacing the generic _eb_tower / _hB_vantage boxes. Helper prefix _zzE_ (self-contained).
# Water-facing (SW, bearing 235) faces carry the relief (balcony ladders, curtain-wall mullions, setback terraces); backsides stay flat. Footprints / heights / keep-outs
# are the old registration (OSM boxes), the facade, massing and crowns are rebuilt. Crowns are recalled / plausible, not surveyed (see per-tower comments).
_zzE_REPLACE = ("Spire", "Pinnacle on the Park", "Park 12", "800 Broadway", "The Mark", "Park & Market", "Vantage Pointe")
heroes[:] = [h_ for h_ in heroes if h_.name not in _zzE_REPLACE]

def _zzE_dir(h, bearing=235.0):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(h.heading)
    return (wx * math.sin(r) + wy * math.cos(r), -wx * math.cos(r) + wy * math.sin(r))

def _zzE_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _zzE_off(ring, d):
    ring = ccw(ring); n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            l = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0
            return ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        n1, n2 = nrm(p0, p1), nrm(p1, p2)
        k = d / max(0.35, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _zzE_rr(hx, hy, r, n=3, cx=0.0, cy=0.0):
    """Rounded rectangle, CCW, n segments per corner."""
    pts = []
    for sx, sy, a0 in ((1, -1, -90), (1, 1, 0), (-1, 1, 90), (-1, -1, 180)):
        ccx, ccy = cx + sx * (hx - r), cy + sy * (hy - r)
        for k in range(n + 1):
            a = math.radians(a0 + 90.0 * k / n); pts.append((ccx + r * math.cos(a), ccy + r * math.sin(a)))
    return pts

def _zzE_edges(ring, wd=None, thr=-0.05, minlen=0.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < max(minlen, 1e-6): continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wd and n[0] * wd[0] + n[1] * wd[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _zzE_fins(h, g, ring, z0, z1, bay, w, d, wd, thr=-0.05, minlen=5.0, margin=0.3):
    for a, b, L, t, n, i in _zzE_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
            h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
            h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _zzE_slabs(h, g, ring, z0, z1, pitch, th, d, wd, thr=-0.05, minlen=0.5, under=True, first=1.0):
    ring = ccw(ring); off = _zzE_off(ring, d); n_ = len(ring)
    for a, b, L, t, n, i in _zzE_edges(ring, wd, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        z = z0 + pitch * first
        while z < z1 - 0.3:
            h.quad(g, (oa[0], oa[1], z - th), (ob[0], ob[1], z - th), (ob[0], ob[1], z), (oa[0], oa[1], z))
            if under: h.quad(g, (a[0], a[1], z - th), (b[0], b[1], z - th), (ob[0], ob[1], z - th), (oa[0], oa[1], z - th))
            z += pitch

def _zzE_cornice(h, ring, z, g="stone", d=0.5, t=0.9):
    h.prism(g, _zzE_off(ring, d), z, z + t, top=False)

def _zzE_roof(h, ring, z, par=0.9, g="stone"):
    """Flat roof with a thin parapet ring."""
    h.cap("roof", ring, z, True)
    h.prism(g, ring, z, z + par, top=False)

def _zzE_mech(h, c, m, top):
    h.obox("concrete", c[0], c[1], 0.0, m * 0.2, m * 0.14, top, top + 3.2)
    h.obox("metal", c[0] + m * 0.22, c[1] - m * 0.12, 0.0, 1.6, 1.2, top, top + 2.2)
    h.obox("roof", c[0] - m * 0.24, c[1] + m * 0.15, 0.0, 1.4, 1.0, top, top + 1.6)

def _zzE_mast(h, x, y, z, ln, r=0.15):
    h.beam("metal", (x, y, z), (x, y, z + ln), r)

def _zzE_lobby(h, ring, pod, wd, bay=4.4, pier="stone", bandg="stone"):
    h.prism("darkglass", ring, SK, pod, top=False)
    _zzE_fins(h, pier, ring, 0.0, pod, bay, 0.8, 0.45, wd, -0.05, 5.0, 0.5)
    _zzE_cornice(h, ring, pod, bandg, 0.5, 0.9)
    return pod + 0.9

def _zzE_balc(h, ring, z0, z1, fl, wd, wall, bay=4.4, bal=1.5, slab="paint", rail="glass", fin="paint", skip=2.5, every=1, party=2, minlen=4.0, thr=-0.05, tone=22, pane="glass"):
    """Cladding prism + per-floor balcony ladder on the water-facing walls: a glazing recess (alternating pane / darkglass) every bay, a projecting slab with a glass rail,
    party-wall fins every `party` bays. Wall groups other than glass/precast stay flat so only these panes read as windows."""
    ring = ccw(ring); h.prism(wall, ring, z0, z1, top=False)
    nfl = int((z1 - z0 + 0.01) // fl)
    for a, b, L, t, n, i in _zzE_edges(ring, wd, thr, minlen):
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        u0, u1 = skip, L - skip
        if u1 - u0 < 3.0: u0, u1 = 0.4, L - 0.4
        nb = max(1, int(round((u1 - u0) / bay)))
        for f in range(nfl):
            zb = z0 + f * fl
            for k in range(nb):
                ua = u0 + (u1 - u0) * k / nb + 0.3; ub = u0 + (u1 - u0) * (k + 1) / nb - 0.3
                r = _zzE_hash(a[0] + ua, a[1] + ub, zb) % 100
                g = "darkglass" if r < tone else pane
                h.quad(g, P(ua, 0.06, zb + 0.5), P(ub, 0.06, zb + 0.5), P(ub, 0.06, zb + fl - 0.55), P(ua, 0.06, zb + fl - 0.55))
            if (f + 1) % every == 0 and f + 1 < nfl + 1:
                zt = zb + fl
                h.quad(slab, P(u0, bal, zt - 0.4), P(u1, bal, zt - 0.4), P(u1, bal, zt), P(u0, bal, zt))              # slab edge
                h.quad(slab, P(u0, 0, zt - 0.4), P(u1, 0, zt - 0.4), P(u1, bal, zt - 0.4), P(u0, bal, zt - 0.4))      # soffit
                if rail: h.quad(rail, P(u0, bal - 0.05, zt), P(u1, bal - 0.05, zt), P(u1, bal - 0.05, zt + 1.05), P(u0, bal - 0.05, zt + 1.05))
    # rounded corners: the facets wrap a glass strip and a slimmer slab edge each floor
    for a, b, L, t, n, i in _zzE_edges(ring, wd, thr, 0.0):
        if L >= minlen: continue
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for f in range(nfl):
            zb = z0 + f * fl; zt = zb + fl
            h.quad(pane, P(0, 0.05, zb + 0.5), P(L, 0.05, zb + 0.5), P(L, 0.05, zt - 0.55), P(0, 0.05, zt - 0.55))
            if (f + 1) % every == 0:
                h.quad(slab, P(0, 0.9, zt - 0.4), P(L, 0.9, zt - 0.4), P(L, 0.9, zt), P(0, 0.9, zt))
                h.quad(slab, P(0, 0, zt - 0.4), P(L, 0, zt - 0.4), P(L, 0.9, zt - 0.4), P(0, 0.9, zt - 0.4))
    if fin: _zzE_fins(h, fin, ring, z0, z1, bay * party, 0.45, 0.5, wd, thr, 5.0, 0.4)

def _zzE_glass(h, ring, z0, z1, fl, wd, gg="glass", mull="metal", bay=3.0, spand="precast", thr=-0.05, mw=0.3, md=0.3, sth=0.9, every=1):
    """Curtain wall: glass skin (runtime window projection), slim mullion fins, spandrel slab edge every `every` floors on the water-facing walls."""
    ring = ccw(ring); h.prism(gg, ring, z0, z1, top=False)
    _zzE_fins(h, mull, ring, z0, z1, bay, mw, md, wd, thr, 4.0, 0.2)
    if spand: _zzE_slabs(h, spand, ring, z0, z1, fl * every, sth, 0.14, wd, thr, 4.0, under=False)

def _zzE_band(h, g, ring, z0, z1, d, wd, thr=-0.05, minlen=3.0):
    ring = ccw(ring); off = _zzE_off(ring, d); n_ = len(ring)
    for a, b, L, t, n, i in _zzE_edges(ring, wd, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        h.quad(g, (oa[0], oa[1], z0), (ob[0], ob[1], z0), (ob[0], ob[1], z1), (oa[0], oa[1], z1))

def _zzE_block(h, ring, H, body, wd, fl=3.2):
    """A low podium / garage on its OSM ring (kept so the keep-out never leaves a hole): body wall, slab edges + pilasters on the water-facing edges, coping."""
    ring = ccw(ring); h.prism(body, ring, SK, H, top_g="roof")
    _zzE_slabs(h, "concrete", ring, 0.0, H, fl, 0.5, 0.25, wd, 0.0, 5.0, under=False, first=1.0)
    _zzE_fins(h, "paint", ring, 1.0, H, 6.0, 0.5, 0.3, wd, 0.0, 5.0, 0.4)
    h.prism("stone", _zzE_off(ring, 0.35), H, H + 0.7, top=False)

def _zzE_blades(h, ring, z, hts, g="glass", frame="metal", bay=4.0, th=0.45, dep=1.8, thr=-0.6):
    """Tall free-standing vertical blades along a ring (glass fin crown). hts: cycle of blade heights above z; blades parallel to the wall, tops mitred by a thin metal cap."""
    ring = ccw(ring); k = 0
    for a, b, L, t, n, i in _zzE_edges(ring, None, -2.0, 3.0):
        nb = max(1, int(round(L / bay)))
        for j in range(nb):
            u0 = L * j / nb + 0.25; u1 = L * (j + 1) / nb - 0.25
            ht = hts[(k + j) % len(hts)]; k += 1
            P = lambda u, o, zz: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, zz)
            for o0, o1, nn in ((0.0, th, 1), (th, 0.0, -1)):
                pass
            # outer face (outward normal), inner face, ends, top (slim tapered blade: the top edge is 55 % of the blade width)
            ui0, ui1 = u0 + (u1 - u0) * 0.22, u1 - (u1 - u0) * 0.22
            h.poly(g, [P(u0, th, z), P(u1, th, z), P(ui1, th, z + ht), P(ui0, th, z + ht)])
            h.poly(g, [P(u1, 0, z), P(u0, 0, z), P(ui0, 0, z + ht), P(ui1, 0, z + ht)])
            h.poly(g, [P(u1, th, z), P(u1, 0, z), P(ui1, 0, z + ht), P(ui1, th, z + ht)])
            h.poly(g, [P(u0, 0, z), P(u0, th, z), P(ui0, th, z + ht), P(ui0, 0, z + ht)])
            h.poly(frame, [P(ui0, th, z + ht), P(ui1, th, z + ht), P(ui1, 0, z + ht), P(ui0, 0, z + ht)])

# ============================================================================================================================================
# SPIRE: ~143 m (OSM 25863) cream-white balcony tower, rounded corners, two setbacks and a glass lantern with a slim spire (the name). Podium rebuilt from the OSM ring.
_ZZE_SPIRE_POD = [(42.1, 17.9), (-18.0, 14.3), (-15.8, -18.3), (13.2, -16.2), (17.1, -13.5), (17.6, -23.6), (-17.9, -25.4), (-17.2, -38.9), (0.8, -38.0), (1.8, -57.6), (-14.2, -58.4), (-12.8, -74.9),
                  (29.8, -72.7), (33.9, -74.0), (38.3, -72.2), (39.5, -66.6), (38.1, -48.6), (44.6, -48.3)]
def _zzE_spire():
    h = Hero("Spire", 32.710208, -117.150970, 93.0, 26.5, 17.0); wd = _zzE_dir(h)
    H = 143.0; fl = 3.1; c = (0.0, 0.0)
    _zzE_block(h, _ZZE_SPIRE_POD, 19.0, "precast", wd)
    r0 = _zzE_rr(24.0, 14.5, 5.0, 3)
    z = _zzE_lobby(h, r0, 9.0, wd, 4.4)
    # shaft 1: balcony ladder, a stone mid-belt (mechanical floor) at ~62 m
    _zzE_balc(h, r0, z, 62.0, fl, wd, "paint", 4.4, 1.5, "paint", "glass", "paint", 2.5, 1, 2, 3.0)
    _zzE_cornice(h, r0, 62.0, "stone", 0.6, 1.6)
    _zzE_balc(h, r0, 63.6, 101.0, fl, wd, "paint", 4.4, 1.5, "paint", "glass", "paint", 2.5, 1, 2, 3.0)
    _zzE_cornice(h, r0, 101.0, "stone", 0.7, 1.0)
    # setback 1: 3 m in on the long face, 4 m on the ends, terrace roof with a rail
    r1 = _zzE_rr(21.0, 12.2, 4.5, 3)
    h.cap("roof", r0, 102.0, True)
    _zzE_balc(h, r1, 102.0, 127.0, fl, wd, "paint", 4.2, 1.3, "paint", "glass", "paint", 2.2, 1, 2, 3.0)
    _zzE_cornice(h, r1, 127.0, "stone", 0.6, 1.0)
    # setback 2: glass-cornered upper mass (curtain wall) with a vertical metal rib pattern
    r2 = _zzE_rr(15.5, 9.0, 4.0, 3)
    h.cap("roof", r1, 128.0, True)
    _zzE_glass(h, r2, 128.0, 138.0, fl, wd, "glass", "metal", 2.6, "paint", mw=0.3, md=0.35)
    # lantern roof ring and the spire
    h.prism("stone", _zzE_off(r2, 0.5), 138.0, 139.2, top_g="roof")
    r3 = _zzE_rr(7.5, 4.8, 2.2, 2); h.prism("glass", r3, 139.2, H, top_g="roof")
    _zzE_fins(h, "metal", r3, 139.2, H, 2.5, 0.25, 0.3, wd, -2.0, 2.0, 0.2)
    h.pyramid("metal", _zzE_off(r3, 0.3), H, H + 5.0)
    _zzE_mast(h, 0.0, 0.0, H + 5.0, 14.0, 0.18)
    h.obox("concrete", 9.0, -5.5, 0.0, 2.6, 2.0, 128.0, 131.0); h.obox("metal", -9.0, 5.0, 0.0, 2.0, 1.4, 128.0, 130.2)   # roof plant either side of the lantern

# ============================================================================================================================================
# PINNACLE ON THE PARK: the second tower (OSM 25862, ~143 m), pale cream balcony tower on a chamfered plan whose crown is a ring of tall slim glass fins of varying height
# (the distinctive "pinnacle" crown), over a glass-and-concrete setback.
def _zzE_pinnacle():
    h = Hero("Pinnacle on the Park", 32.709728, -117.150778, 0.0, 22.5, 15.5); wd = _zzE_dir(h)
    H = 143.0; fl = 3.1
    r0 = chamfer(20.0, 13.0, 3.2)
    z = _zzE_lobby(h, r0, 9.0, wd, 4.0)
    _zzE_balc(h, r0, z, 56.0, fl, wd, "stucco", 4.0, 1.6, "paint", "glass", "paint", 2.2, 1, 2, 3.0)
    _zzE_cornice(h, r0, 56.0, "paint", 0.5, 1.5)
    _zzE_balc(h, r0, 57.5, 100.0, fl, wd, "stucco", 4.0, 1.6, "paint", "glass", "paint", 2.2, 1, 2, 3.0)
    _zzE_cornice(h, r0, 100.0, "paint", 0.7, 1.0)
    # upper stage: recessed glass-cornered curtain wall behind a terrace
    r1 = chamfer(17.0, 10.8, 3.0)
    h.cap("roof", r0, 101.0, True)
    _zzE_glass(h, r1, 101.0, 124.0, fl, wd, "glass", "paint", 3.0, "paint", mw=0.35, md=0.35, sth=0.8)
    _zzE_cornice(h, r1, 124.0, "stone", 0.6, 1.0)
    h.cap("roof", r1, 125.0, True)
    # crown: perimeter ring of tall tapered glass blades (heights 9..18 m) around a lower glass core
    rb = chamfer(15.0, 9.0, 2.5)
    _zzE_blades(h, rb, 125.0, (17.0, 12.0, 18.0, 10.0, 15.0, 11.0), "glass", "metal", 4.0, 0.5, 1.6)
    rc = chamfer(10.0, 5.5, 1.5); h.prism("glass", rc, 125.0, 133.0, top_g="roof")
    _zzE_fins(h, "metal", rc, 125.0, 133.0, 3.0, 0.25, 0.25, wd, -2.0, 2.0, 0.2)
    h.obox("metal", 0.0, 0.0, 0.0, 3.0, 2.0, 133.0, 135.0)
    _zzE_mast(h, 0.0, 0.0, 135.0, 8.0, 0.15)   # top is ~143 (blade tops 143)

# ============================================================================================================================================
# PARK 12: ~136 m precast / glass balcony tower on a chamfered plan; vertical pier lines at the corners, a belt cornice two-thirds up, a stepped crown with an open louvre screen.
def _zzE_park12():
    h = Hero("Park 12", 32.706596, -117.154980, 14.0, 40.0, 28.0); wd = _zzE_dir(h)
    H = 136.0; fl = 3.0
    for rr_, hh_ in (([(-14.8, 29.3), (-16.5, 36.1), (-14.1, 36.8), (15.1, 19.2), (19.6, 21.9), (28.5, 7.0), (36.7, 7.5), (42.6, 4.3), (47.6, 15.4), (-19.4, 54.0), (-25.6, 56.1), (-30.4, 52.3),
                      (-28.9, 46.5), (-30.3, 45.7), (-25.4, 28.2)], 26.0),
                     ([(19.0, -10.0), (40.0, -10.0), (40.0, 8.0), (19.0, 8.0)], 118.0),
                     ([(19.0, 8.0), (40.0, 8.0), (40.0, 22.0), (-17.0, 22.0), (-17.0, 15.0), (19.0, 15.0)], 92.0)):
        _zzE_block(h, rr_, hh_, "precast", wd)
    r0 = _zzE_rr(18.0, 12.0, 3.0, 2)
    z = _zzE_lobby(h, r0, 8.0, wd, 4.2)
    _zzE_balc(h, r0, z, 88.0, fl, wd, "precast", 4.2, 1.4, "paint", "glass", "paint", 2.0, 1, 2, 3.0, tone=26)
    # belt cornice with a dark service-floor strip
    _zzE_cornice(h, r0, 88.0, "stone", 0.7, 1.2)
    _zzE_band(h, "darkglass", r0, 89.2, 92.2, 0.12, wd)
    _zzE_balc(h, r0, 92.2, 127.0, fl, wd, "precast", 4.2, 1.4, "paint", "glass", "paint", 2.0, 1, 2, 3.0, tone=26)
    _zzE_cornice(h, r0, 127.0, "stone", 0.6, 1.0)
    # crown: stepped with a louvre screen ring and corner posts
    r1 = _zzE_rr(15.5, 10.0, 2.5, 2)
    h.cap("roof", r0, 128.2, True)
    h.prism("paint", r1, 128.2, 131.0, top_g="roof")
    _zzE_slabs(h, "metal", r1, 128.2, 131.0, 1.4, 0.4, 0.15, wd, -2.0, 2.0, under=False, first=1.0)
    r2 = _zzE_rr(11.0, 6.5, 2.0, 2); h.prism("stone", r2, 131.0, H - 2.0, top_g="roof")
    _zzE_fins(h, "metal", r2, 131.0, H - 2.0, 2.4, 0.25, 0.3, wd, -0.1, 2.5, 0.2)
    for sx in (-1, 1):
        for sy in (-1, 1): h.box("stone", sx * 9.2 - 0.5, sx * 9.2 + 0.5, sy * 5.0 - 0.5, sy * 5.0 + 0.5, H - 2.0, H + 2.2)
    h.box("metal", -9.7, 9.7, -0.2, 0.2, H + 2.0, H + 2.4); h.box("metal", -0.2, 0.2, -5.5, 5.5, H + 2.0, H + 2.4)
    h.obox("concrete", 0.0, 0.0, 0.0, 4.0, 2.4, H - 2.0, H + 1.0)

# ============================================================================================================================================
# 800 BROADWAY: ~147 m glass curtain-wall slab (49 x 27) on a 22 m stone podium: expressed vertical metal mullions, dark louvre floors every 14 storeys, two stepped setbacks on the
# bay corner and a metal-frame louvre screen crown with a slanted top. (Recalled / plausible; identified by lat/lon + height.)
def _zzE_800b():
    h = Hero("800 Broadway", 32.715991, -117.156917, 89.0, 27.0, 16.0); wd = _zzE_dir(h)
    H = 147.0; fl = 3.4
    _zzE_block(h, [(24.4, 13.2), (-36.3, 13.2), (-36.2, -12.9), (24.5, -13.5)], 22.0, "stone", wd, 3.6)
    r0 = rect(24.5, 13.5)
    z = _zzE_lobby(h, r0, 10.0, wd, 4.5, "metal", "stone")
    zz = z
    for z1, tier in ((52.0, 0), (96.0, 1)):
        _zzE_glass(h, r0, zz, z1, fl, wd, "glass", "metal", 3.0, "precast", mw=0.35, md=0.45, sth=1.0)
        zz = z1
    _zzE_glass(h, r0, zz, 112.0, fl, wd, "glass", "metal", 3.0, "precast", mw=0.35, md=0.45, sth=1.0)
    for zb in (52.0, 96.0): _zzE_band(h, "darkglass", r0, zb, zb + 3.4, 0.35, wd); _zzE_cornice(h, r0, zb + 3.4, "metal", 0.45, 0.6)
    _zzE_cornice(h, r0, 112.0, "stone", 0.5, 1.0)
    # upper tower: south-west corner stepped back, vertical-rib glass
    r1 = [(-24.5, -10.0), (-18.0, -10.0), (-18.0, -13.5), (24.5, -13.5), (24.5, 13.5), (-24.5, 13.5)]
    r1 = [(-21.5, -9.5), (-15.0, -9.5), (-15.0, -13.5), (24.5, -13.5), (24.5, 13.5), (-21.5, 13.5)]
    h.cap("roof", r0, 113.0, True)
    _zzE_glass(h, r1, 113.0, 139.0, fl, wd, "glass", "metal", 3.0, "precast", mw=0.35, md=0.5, sth=1.0)
    _zzE_cornice(h, r1, 139.0, "metal", 0.5, 0.8)
    # crown: louvre-screen box with open steel frame and a slanted (south-west falling) top
    rc = rect(18.0, 9.8, 1.0, 0.0)
    h.cap("roof", r1, 139.8, True)
    h.prism("darkglass", rc, 139.8, H - 1.0, top=False)
    _zzE_fins(h, "metal", rc, 139.8, H - 1.0, 1.4, 0.2, 0.3, wd, -2.0, 2.0, 0.1)
    for sx in (-1, 1):
        for sy in (-1, 1): h.box("metal", 1.0 + sx * 18.0 - 0.4, 1.0 + sx * 18.0 + 0.4, sy * 9.8 - 0.4, sy * 9.8 + 0.4, 139.8, H + 2.5)
    xs0, xs1 = -17.0, 19.0
    for yy in (-9.8, 9.8): h.quad("metal", (xs0, yy - 0.3, H - 1.0), (xs1, yy - 0.3, H - 1.0), (xs1, yy + 0.3, H - 1.0), (xs0, yy + 0.3, H - 1.0))
    h.cap("roof", rc, H - 1.0, True)
    h.box("metal", xs0, xs1, -10.2, -9.4, H - 1.0, H + 0.6); h.box("metal", xs0, xs1, 9.4, 10.2, H - 1.0, H + 0.6)
    _zzE_mech(h, (4.0, 0.0), 16.0, H - 1.0)

# ============================================================================================================================================
# THE MARK: ~117 m, 60 x 22 slab (Gaslamp / Broadway): warm stucco balcony tower split into three bays by two full-height vertical slots on the long faces, glass corners and a
# sloped steel-trellis crown. (Recalled / plausible.)
def _zzE_mark():
    h = Hero("The Mark", 32.711135, -117.156953, 90.0, 32.5, 13.5); wd = _zzE_dir(h)
    H = 117.0; fl = 3.0
    # long faces notched twice
    S, N = -11.0, 11.0
    ring = [(-30.0, S), (-17.0, S), (-17.0, S + 4.0), (-13.0, S + 4.0), (-13.0, S), (13.0, S), (13.0, S + 4.0), (17.0, S + 4.0), (17.0, S), (30.0, S),
            (30.0, N), (17.0, N), (17.0, N - 4.0), (13.0, N - 4.0), (13.0, N), (-13.0, N), (-13.0, N - 4.0), (-17.0, N - 4.0), (-17.0, N), (-30.0, N)]
    z = _zzE_lobby(h, ring, 8.0, wd, 4.8, "stone", "stone")
    _zzE_balc(h, ring, z, 62.0, fl, wd, "stucco", 4.8, 1.3, "paint", "glass", "paint", 2.0, 1, 2, 3.0, tone=20)
    _zzE_cornice(h, ring, 62.0, "stone", 0.5, 1.2)
    _zzE_balc(h, ring, 63.2, 104.0, fl, wd, "stucco", 4.8, 1.3, "paint", "glass", "paint", 2.0, 1, 2, 3.0, tone=20)
    # glass at the notch backs: accent the slots
    for xc in (-15.0, 15.0):
        h.quad("glass", (xc - 2.0, S + 4.05, 9.0), (xc + 2.0, S + 4.05, 9.0), (xc + 2.0, S + 4.05, 104.0), (xc - 2.0, S + 4.05, 104.0))
    _zzE_cornice(h, ring, 104.0, "stone", 0.6, 1.0)
    h.cap("roof", ring, 105.0, True)
    # crown: glass lantern band, then a sloped steel trellis (rafters rising toward the bay side) on posts
    rl = rect(26.0, 7.5); h.prism("glass", rl, 105.0, H - 5.0, top=False)
    _zzE_fins(h, "metal", rl, 105.0, H - 5.0, 3.0, 0.3, 0.3, wd, -2.0, 2.0, 0.2)
    zt = H - 5.0
    for sx in (-1, 1):
        for sy in (-1, 1): h.box("paint", sx * 28.0 - 0.45, sx * 28.0 + 0.45, sy * 9.0 - 0.45, sy * 9.0 + 0.45, 105.0, zt + 1.5)
    for k in range(-5, 6):                                                                                                  # sloped rafters, high on the north (landward) side
        x = k * 5.2
        h.beam("paint", (x, -9.4, zt + 1.0), (x, 9.4, zt + 5.0), 0.28)
    h.beam("paint", (-28.0, -9.0, zt + 1.0), (28.0, -9.0, zt + 1.0), 0.3); h.beam("paint", (-28.0, 9.0, zt + 5.0), (28.0, 9.0, zt + 5.0), 0.3)
    _zzE_mech(h, (0.0, 0.0), 18.0, H - 5.0)

# ============================================================================================================================================
# PARK & MARKET: ~110 m, 56 x 31 chamfered tower: a podium of stucco / glass floors, a three-step terraced crown (stepping to the bay) with glass corners and a screen. (Plausible.)
def _zzE_pm():
    h = Hero("Park & Market", 32.712258, -117.154413, 179.0, 30.5, 18.0); wd = _zzE_dir(h)
    H = 110.0; fl = 3.1
    r0 = chamfer(28.0, 15.5, 2.5)
    z = _zzE_lobby(h, r0, 8.0, wd, 4.6, "stone", "stone")
    _zzE_glass(h, r0, z, 22.0, fl, wd, "glass", "paint", 3.2, "precast", mw=0.35, md=0.3, sth=0.9)                          # glassy lower floors
    _zzE_cornice(h, r0, 22.0, "stone", 0.5, 1.0)
    _zzE_balc(h, r0, 23.0, 70.0, fl, wd, "stucco", 4.6, 1.5, "paint", "glass", "paint", 2.5, 1, 2, 3.0)
    _zzE_cornice(h, r0, 70.0, "stone", 0.6, 1.2)
    h.cap("roof", r0, 71.2, True)
    r1 = chamfer(23.0, 12.0, 2.5)
    _zzE_balc(h, r1, 71.2, 92.0, fl, wd, "stucco", 4.4, 1.4, "paint", "glass", "paint", 2.2, 1, 2, 3.0)
    _zzE_cornice(h, r1, 92.0, "stone", 0.5, 1.0)
    h.cap("roof", r1, 93.0, True)
    r2 = chamfer(16.0, 8.5, 2.0)
    _zzE_glass(h, r2, 93.0, H - 4.0, fl, wd, "glass", "metal", 2.8, "paint", mw=0.3, md=0.3, sth=0.8)
    h.prism("stone", _zzE_off(r2, 0.5), H - 4.0, H - 3.0, top_g="roof")
    r3 = chamfer(9.5, 4.8, 1.2); h.prism("concrete", r3, H - 3.0, H, top_g="roof")
    _zzE_fins(h, "metal", r3, H - 3.0, H, 2.2, 0.25, 0.3, wd, -2.0, 2.0, 0.2)
    _zzE_mech(h, (0.0, 0.0), 14.0, H - 3.0)
    h.obox("metal", -9.0, 4.0, 0.0, 1.4, 1.2, H - 3.0, H - 1.0)

# ============================================================================================================================================
# VANTAGE POINTE: 41-storey, ~128 m L-plan Cortez Hill condo tower, cream stucco with a balcony ladder on every floor, two terraced setbacks and a flat canopy-roof crown with a
# pergola ring. Anchor shifted (1.75, -1.35) from the OSM box centre exactly as the old build did.
def _zzE_vantage():
    dx, dy = 1.75, -1.35
    r_ = math.radians(90.0); ex = (math.sin(r_), math.cos(r_)); ey = (-math.cos(r_), math.sin(r_))
    e = dx * ex[0] + dy * ey[0]; n = dx * ex[1] + dy * ey[1]
    lat = 32.71849 + n / 111194.9; lon = -117.156264 + e / (111194.9 * math.cos(math.radians(32.71849)))
    h = Hero("Vantage Pointe", lat, lon, 90.0, 17.85, 14.35); wd = _zzE_dir(h)
    ring = ccw([(x - dx, y - dy) for x, y in [(-15.8, 12.7), (19.3, 12.7), (18.8, -5.8), (6.3, -5.3), (6.3, -15.4), (-15.8, -15.4)]])
    H = 128.0; fl = 3.1; z0 = 30.0
    # garage podium (OSM 7769, 33 m) is kept by the keep-out: tower begins at 30 m
    _zzE_balc(h, ring, z0, 70.0, fl, wd, "stucco", 4.4, 1.5, "paint", "glass", "precast", 2.4, 1, 2, 3.0, thr=-0.05)
    _zzE_cornice(h, ring, 70.0, "precast", 0.6, 1.3)
    _zzE_balc(h, ring, 71.3, 105.0, fl, wd, "stucco", 4.4, 1.5, "paint", "glass", "precast", 2.4, 1, 2, 3.0, thr=-0.05)
    _zzE_cornice(h, ring, 105.0, "precast", 0.7, 1.0)
    h.cap("roof", ring, 106.0, True)
    c = centroid(ring)
    r1 = scale(ring, 0.86, c)
    _zzE_balc(h, r1, 106.0, H - 8.0, fl, wd, "stucco", 4.2, 1.3, "paint", "glass", "precast", 2.2, 1, 2, 3.0, thr=-0.05)
    _zzE_cornice(h, r1, H - 8.0, "precast", 0.5, 1.0)
    h.cap("roof", r1, H - 7.0, True)
    r2 = scale(ring, 0.66, c)
    h.prism("glass", r2, H - 7.0, H - 2.0, top=False); _zzE_fins(h, "paint", r2, H - 7.0, H - 2.0, 3.2, 0.3, 0.3, wd, -0.05, 2.5, 0.2)
    h.prism("stone", _zzE_off(r2, 1.8), H - 2.0, H, top_g="roof")                                                          # overhanging crown canopy
    for p in _zzE_off(scale(ring, 0.86, c), -0.4)[::1]: h.box("paint", p[0] - 0.35, p[0] + 0.35, p[1] - 0.35, p[1] + 0.35, H - 7.0, H - 2.0)   # pergola posts at the setback roof corners
    _zzE_mast(h, c[0], c[1], H, 7.0, 0.25)
    h.obox("concrete", c[0] - 3.0, c[1] + 2.0, 0.0, 2.6, 2.0, H, H + 2.6)

_zzE_spire(); _zzE_pinnacle(); _zzE_park12(); _zzE_800b(); _zzE_mark(); _zzE_pm(); _zzE_vantage()
