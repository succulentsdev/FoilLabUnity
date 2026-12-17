# hero_D_b02_b05.py: East Village / Ballpark / Convention-east towers from Shots/MapAudit/unmodeled/list.json batches B02 + B05 (14 heroes + the east hall).
# Anchors/headings/footprint box/heights are the audit list (OSM oriented boxes, local x along the compass heading); crowns and facade rhythm are from memory of the
# skyline, not surveyed. Far-field read (150 m+), water-facing (SW) faces only: dark recessed glazing behind deep piers, a slab edge every floor or two, seeded pane tints,
# a stone podium cornice and a setback crown with its own plant/screen. Private helpers (_eb_*): this file stands alone.
# Spire = OSM 25863/25864 (48x29, capped at ~146 m); Pinnacle on the Park = the real second tower OSM 25862 (40x26, 146 m, 55 m SW of Spire). Low OSM podium/garage rings the keep-outs
# clear are rebuilt as `extras` (ring in the hero frame, height, body) from the OSM footprints (simplified), so the keep-out never leaves a hole. Body colour varies per tower.

def _eb_off(ring, d):
    n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            l = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0
            return ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        n1, n2 = nrm(p0, p1), nrm(p1, p2)
        k = d / max(0.35, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _eb_dir(h, bearing=225.0):
    b = math.radians(bearing); wx, wy = math.sin(b), math.cos(b); r = math.radians(h.heading)
    return (wx * math.sin(r) + wy * math.cos(r), -wx * math.cos(r) + wy * math.sin(r))

def _eb_edges(ring, wdir=None, thr=-0.1, minlen=0.0):
    ring = ccw(ring); out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < max(minlen, 1e-6): continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if wdir and n[0] * wdir[0] + n[1] * wdir[1] < thr: continue
        out.append((a, b, L, t, n, i))
    return out

def _eb_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _eb_fins(h, g, ring, z0, z1, bay, w, d, wd, thr=0.0, minlen=5.0, margin=0.3):
    for a, b, L, t, n, i in _eb_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
            h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
            h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _eb_slabs(h, g, ring, z0, z1, pitch, th, d, wd, thr=0.0, minlen=5.0, under=True, first=1.0):
    off = _eb_off(ccw(ring), d); r = ccw(ring); n_ = len(r)
    for a, b, L, t, n, i in _eb_edges(r, wd, thr, minlen):
        oa, ob = off[i], off[(i + 1) % n_]
        z = z0 + pitch * first
        while z < z1 - 0.3:
            h.quad(g, (oa[0], oa[1], z - th), (ob[0], ob[1], z - th), (ob[0], ob[1], z), (oa[0], oa[1], z))
            if under: h.quad(g, (a[0], a[1], z - th), (b[0], b[1], z - th), (ob[0], ob[1], z - th), (oa[0], oa[1], z - th))
            z += pitch

def _eb_panes(h, ring, z0, z1, bay, pitch, wd, groups, thr=0.0, minlen=5.0, margin=0.3, w=0.4, d=0.05):
    """Seeded pane tones: one cell per bay per `pitch`, some re-skinned (groups = ((frac_upper, group), ...))."""
    for a, b, L, t, n, i in _eb_edges(ring, wd, thr, minlen):
        nb = max(1, int(round((L - 2 * margin) / bay)))
        P = lambda u, z: (a[0] + t[0] * u + n[0] * d, a[1] + t[1] * u + n[1] * d, z)
        for k in range(nb):
            ua = margin + (L - 2 * margin) * k / nb + w; ub = margin + (L - 2 * margin) * (k + 1) / nb - w
            if ub <= ua: continue
            z = z0
            while z + pitch <= z1 + 1e-6:
                r = _eb_hash(a[0] + ua, a[1], z) % 100
                for fr, g in groups:
                    if r < fr:
                        h.quad(g, P(ua, z + 0.3), P(ub, z + 0.3), P(ub, z + pitch - 0.3), P(ua, z + pitch - 0.3)); break
                z += pitch

def _eb_mech(h, c, m, top, big="concrete"):
    h.obox(big, c[0], c[1], 0.0, m * 0.2, m * 0.14, top, top + 3.2)
    h.obox("metal", c[0] + m * 0.22, c[1] - m * 0.12, 0.0, 1.6, 1.2, top, top + 2.2)
    h.obox("roof", c[0] - m * 0.24, c[1] + m * 0.15, 0.0, 1.4, 1.0, top, top + 1.6)
    h.beam("metal", (c[0] + m * 0.22, c[1] - m * 0.12, top + 2.2), (c[0] + m * 0.22, c[1] - m * 0.12, top + 8.0), 0.15)

def _eb_block(h, ring, H, body, wd, fl=3.2):
    """A low podium / garage / annex mass on its OSM ring: body wall, slab bands + pilasters + dark ribbon on the water-facing edges only, coping."""
    ring = ccw(ring)
    h.prism(body, ring, SK, H, top_g="roof")
    tall = H > 50.0
    _eb_slabs(h, "paint" if tall else "concrete", ring, 0.0, H, fl * (2 if tall else 1), 0.45, 0.25, wd, 0.1, 5.0, under=False, first=1.0)
    _eb_fins(h, "paint" if tall else "concrete", ring, 1.0, H, 6.0 if not tall else 5.0, 0.5, 0.3, wd, 0.1, 5.0, 0.4)
    h.prism("stone", _eb_off(ring, 0.35), H, H + 0.7, top=False)

def _eb_ring(L, W, ch=0.0):
    return chamfer(L / 2, W / 2, ch) if ch > 0 else rect(L / 2, W / 2)

def _eb_tower(name, lat, lon, hdg, L, W, H, body="stucco", style="balc", pod=8.0, fl=3.1, bay=4.4, ch=0.0, crown="step", ccol="paint", every=1, glass="glass",
              base=SK, podL=None, podW=None, podH=0.0, podg="precast", tint=((18, "darkglass"), (30, "window")), crown_h=7.0, extras=(), kx=None, ky=None):
    h = Hero(name, lat, lon, hdg, kx or L / 2 + 2.5, ky or W / 2 + 2.5)
    wd = _eb_dir(h); ring = _eb_ring(L, W, ch); c = (0.0, 0.0); m = min(L, W)
    z0 = base
    if podH > 0:                                    # multi-storey garage / amenity podium wider than the tower (keep-out widened to cover it)
        pl, pw = podL or L * 1.6, podW or W * 1.4
        h.kx = max(h.kx, pl / 2 + 2.0); h.ky = max(h.ky, pw / 2 + 2.0)
        pr = rect(pl / 2, pw / 2)
        h.prism(podg, pr, SK, podH, top_g="roof")
        _eb_slabs(h, "concrete", pr, 0.0, podH, 3.2, 0.5, 0.25, wd, 0.0, 5.0, under=False, first=0.5)
        _eb_fins(h, "paint", pr, 1.0, podH, 6.0, 0.5, 0.3, wd, 0.0, 5.0, 0.4)
        _eb_panes(h, pr, 1.0, podH - 0.5, 6.0, 3.2, wd, ((30, "darkglass"),), 0.0, 5.0, 0.4, 0.8)
        h.prism("stone", _eb_off(pr, 0.4), podH, podH + 0.8, top=False)
        z0 = podH + 0.8
    else:
        h.prism("darkglass", ring, SK, pod, top=False)                              # lobby / retail storey
        _eb_fins(h, "stone", ring, 0.0, pod, 4.4, 0.8, 0.4, wd, 0.0, 5.0)
        h.prism("stone", _eb_off(ring, 0.5), pod, pod + 0.8, top=False)             # cornice
        z0 = pod + 0.8
    hs = H - crown_h
    if style == "glass":                                                            # curtain wall: glass skin, slim mullions, spandrel band every floor
        h.prism(glass, ring, z0, hs, top=False)
        _eb_fins(h, "paint", ring, z0, hs, 3.0, 0.3, 0.25, wd, -0.2, 4.0, 0.2)
        _eb_slabs(h, "precast", ring, z0, hs, fl * every, 0.9, 0.12, wd, -0.2, 4.0, under=False, first=1.0)
        _eb_panes(h, ring, z0 + 0.5, hs - 0.5, 3.0, fl * 2, wd, ((14, "darkglass"), (24, "paint")), -0.2, 4.0, 0.2, 0.4)
    elif style == "punched":                                                        # masonry body, deep piers, recessed dark windows
        h.prism("darkglass", ring, z0, hs, top=False)
        _eb_fins(h, body, ring, z0, hs, bay, 1.1, 0.7, wd, -0.2, 4.0, 0.3)
        _eb_slabs(h, body, ring, z0, hs, fl * every, 0.8, 0.5, wd, -0.2, 4.0, under=False)
        _eb_panes(h, ring, z0 + 0.5, hs - 0.5, bay, fl * 2, wd, ((20, "glass"), (30, "window")), -0.2, 4.0, 0.3, 0.7)
    else:                                                                           # balcony tower: cream shaft, white slab edge each floor, dark glazing ribbon, party-wall fins
        h.prism(body, ring, z0, hs, top=False)
        off = _eb_off(ccw(ring), 0.5); r = ccw(ring); n_ = len(r)
        for a, b, L2, t, n, i in _eb_edges(r, wd, 0.0, 5.0):
            oa, ob = off[i], off[(i + 1) % n_]
            P = lambda u, z: (a[0] + t[0] * u + n[0] * 0.06, a[1] + t[1] * u + n[1] * 0.06, z)
            z = z0 + fl * every
            while z < hs - 0.3:
                h.quad("paint", (oa[0], oa[1], z - 0.4), (ob[0], ob[1], z - 0.4), (ob[0], ob[1], z), (oa[0], oa[1], z))
                h.quad("paint", (a[0], a[1], z - 0.4), (b[0], b[1], z - 0.4), (ob[0], ob[1], z - 0.4), (oa[0], oa[1], z - 0.4))
                zb = z - fl * every + 0.8
                nb = max(1, int(round((L2 - 0.8) / bay)))
                for k in range(nb):
                    u0 = 0.4 + (L2 - 0.8) * k / nb + 0.5; u1 = 0.4 + (L2 - 0.8) * (k + 1) / nb - 0.5
                    r_ = _eb_hash(a[0] + u0, a[1], zb) % 100
                    g = glass if r_ >= tint[-1][0] else ("darkglass" if r_ < tint[0][0] else "window")
                    h.quad(g, P(u0, zb), P(u1, zb), P(u1, z - 0.45), P(u0, z - 0.45))
                z += fl * every
        _eb_fins(h, "paint", ring, z0, hs, bay, 0.4, 0.55, wd, 0.0, 5.0, 0.3)
    h.prism("stone", _eb_off(ring, 0.5), hs, hs + 1.0, top=False)                   # crown cornice
    z = hs + 1.0; cp = ccol
    if crown == "step":                                                             # two setback tiers + plant
        r1 = scale(ring, 0.84, c); r2 = scale(ring, 0.62, c); ha = (crown_h - 1.0) * 0.6
        h.prism(body if body != "precast" else cp, r1, z, z + ha, top_g="roof"); _eb_fins(h, cp, r1, z, z + ha, 4.5, 0.4, 0.3, wd, 0.0, 4.0, 0.3)
        h.prism(cp, r2, z + ha, z + crown_h - 1.0, top_g="roof"); top = z + crown_h - 1.0
        _eb_mech(h, c, m * 0.6, top)
    elif crown == "screen":                                                         # flat roof, open mech screen wall ringed by corner posts
        r1 = scale(ring, 0.9, c); top = z
        h.cap("roof", ring, z, True)
        h.prism(cp, r1, z, z + 3.6, top=False)
        _eb_fins(h, "metal", r1, z, z + 3.6, 3.0, 0.3, 0.1, wd, -0.5, 3.0, 0.2)
        _eb_mech(h, c, m * 0.7, z)
    elif crown == "cap":                                                            # stepped cap with a hipped pyramid and a mast
        r1 = scale(ring, 0.8, c); r2 = scale(ring, 0.5, c); ha = 4.0
        h.prism(body, r1, z, z + ha, top=False); h.pyramid("roof", _eb_off(r1, 0.5), z + ha, z + ha + 4.0)
        h.prism(cp, r2, z + ha + 4.0 - 0.01, z + ha + 6.0, top_g="roof")
        h.beam("metal", (c[0], c[1], z + ha + 6.0), (c[0], c[1], z + ha + 14.0), 0.12); top = z + ha + 6.0
    else:                                                                           # open frame: corner posts + trellis beams (pergola crown)
        r1 = scale(ring, 0.9, c); top = z; h.cap("roof", ring, z, True)
        for p in r1: h.box(cp, p[0] - 0.4, p[0] + 0.4, p[1] - 0.4, p[1] + 0.4, z, z + 5.0)
        xr = max(abs(p[0]) for p in r1); yr = max(abs(p[1]) for p in r1)
        h.box(cp, -xr, xr, -0.25, 0.25, z + 5.0, z + 5.5); h.box(cp, -0.25, 0.25, -yr, yr, z + 5.0, z + 5.5)
        _eb_mech(h, c, m * 0.5, z)
    for er, eh, eb in extras: _eb_block(h, er, eh, eb, wd)
    return h

def _eb_hall(name, lat, lon, hdg, L, W, eave, ridge, kx, ky):
    """Tenth Avenue Marine Terminal transit shed (OSM 7919, 221x126 m): precast walls, a low-pitch ribbed gable roof with a ridge monitor, pilaster bays and panel stripes on the
    waterfront (-y) wall, a row of dock doors under a steel loading canopy on posts. The landward walls stay plain."""
    h = Hero(name, lat, lon, hdg, kx, ky)
    wd = _eb_dir(h); ring = rect(L / 2, W / 2)
    h.prism("precast", ring, SK, eave, top=False)
    h.quad("roof", (-L / 2, -W / 2, eave), (L / 2, -W / 2, eave), (L / 2, 0, ridge), (-L / 2, 0, ridge))                      # low-pitch gable roof, ridge along the long axis
    h.quad("roof", (L / 2, W / 2, eave), (-L / 2, W / 2, eave), (-L / 2, 0, ridge), (L / 2, 0, ridge))
    h.poly("precast", [(L / 2, -W / 2, eave), (L / 2, W / 2, eave), (L / 2, 0, ridge)])                                           # gable ends
    h.poly("precast", [(-L / 2, W / 2, eave), (-L / 2, -W / 2, eave), (-L / 2, 0, ridge)])
    h.box("metal", -L * 0.4, L * 0.4, -3.0, 3.0, ridge, ridge + 1.6, top=True)                                                   # ridge monitor / vent strip
    h.prism("concrete", _eb_off(ring, 0.4), eave - 1.2, eave, top=False)                                                         # eave fascia
    _eb_fins(h, "concrete", ring, 0.0, eave - 1.2, 12.0, 1.0, 0.5, wd, 0.3, 20.0, 0.5)                                           # pilaster bays on the water face only
    _eb_slabs(h, "paint", ring, 6.0, eave - 1.2, 8.0, 0.5, 0.15, wd, 0.3, 20.0, under=False)
    nd = int((L - 20.0) // 24.0)
    for k in range(nd + 1):                                                                                                         # dock doors + canopy posts
        x = -L / 2 + 14.0 + k * 24.0
        h.quad("darkglass", (x, -W / 2 - 0.08, 0.5), (x + 9.0, -W / 2 - 0.08, 0.5), (x + 9.0, -W / 2 - 0.08, 8.0), (x, -W / 2 - 0.08, 8.0))
        h.beam("metal", (x - 6.0, -W / 2 - 6.0, 0.0), (x - 6.0, -W / 2 - 6.0, 9.0), 0.25)
    h.box("steel", -L / 2 + 6.0, L / 2 - 6.0, -W / 2 - 6.4, -W / 2 - 0.1, 9.0, 9.5)                                               # loading canopy
    for sx, sy in ((-0.28, 0.2), (0.1, 0.25), (0.3, 0.1)): h.obox("concrete", sx * L, sy * W, 0.0, 5.0, 3.0, ridge - 2.0, ridge + 1.0)   # roof plant
    return h

# ---- B02 ---------------------------------------------------------------------------------------------------------------------------
# The shed is OSM 7919 (x[-113,108] y[-64,61]): centred 2.5 m / 1.5 m off the old anchor. It is the north end of the Tenth Ave Marine Terminal, not East Village.
_eb_hall("Tenth Ave Marine Terminal Shed", 32.700466, -117.157143, 129.0, 221.0, 126.0, 22.0, 28.0, 111.5, 64.0)
_eb_tower("Park 12", 32.706596, -117.154980, 14.0, 36.0, 24.0, 136.0, "precast", "balc", fl=3.0, bay=4.2, ch=2.5, crown="screen", ccol="stone", crown_h=6.0, kx=40.0, ky=28.0,
          extras=(([(-14.8, 29.3), (-16.5, 36.1), (-14.1, 36.8), (15.1, 19.2), (19.6, 21.9), (28.5, 7.0), (36.7, 7.5), (42.6, 4.3), (47.6, 15.4), (-19.4, 54.0), (-25.6, 56.1), (-30.4, 52.3),
                    (-28.9, 46.5), (-30.3, 45.7), (-25.4, 28.2)], 26.0, "precast"),                                                    # OSM 7933 podium
                  ([(19.0, -10.0), (40.0, -10.0), (40.0, 8.0), (19.0, 8.0)], 118.0, "precast"),                                        # OSM 25860, 118 m east shoulder
                  ([(19.0, 8.0), (40.0, 8.0), (40.0, 22.0), (-17.0, 22.0), (-17.0, 15.0), (19.0, 15.0)], 92.0, "precast")))            # OSM 7947/7948 85-96 m block beside the tower
_eb_tower("Marriott Gaslamp Quarter", 32.708590, -117.158732, 90.0, 61.0, 33.0, 81.0, "precast", "punched", fl=3.1, bay=4.6, crown="cap", pod=9.0, kx=31.5, ky=17.5)   # tight: keeps the 19 / 27 m neighbours 5544 / 5547
_eb_tower("K1 San Diego", 32.708768, -117.153222, 17.0, 57.0, 34.0, 85.0, "stucco", "balc", fl=3.0, bay=5.0, ch=3.5, crown="step", ccol="stone",
          extras=(([(10.8, 42.4), (-27.1, 30.8), (-36.0, 11.9), (-23.0, -32.5), (35.1, -14.7), (17.5, 41.3), (11.7, 39.6)], 15.0, "precast"),))    # OSM 25821 podium
_eb_tower("800 Broadway", 32.715991, -117.156917, 89.0, 49.0, 27.0, 147.0, "glass", "glass", fl=3.4, crown="screen", ccol="metal", glass="glass", pod=10.0,
          extras=(([(24.4, 13.2), (-36.3, 13.2), (-36.2, -12.9), (24.5, -13.5)], 22.0, "stone"),))                                      # OSM 7827 podium
_SPIRE_POD = [(42.1, 17.9), (-18.0, 14.3), (-15.8, -18.3), (13.2, -16.2), (17.1, -13.5), (17.6, -23.6), (-17.9, -25.4), (-17.2, -38.9), (0.8, -38.0), (1.8, -57.6), (-14.2, -58.4), (-12.8, -74.9),
              (29.8, -72.7), (33.9, -74.0), (38.3, -72.2), (39.5, -66.6), (38.1, -48.6), (44.6, -48.3)]
_eb_tower("Spire", 32.710208, -117.150970, 93.0, 48.0, 29.0, 143.0, "paint", "balc", fl=3.1, bay=4.4, ch=3.0, crown="step", ccol="stone", crown_h=6.0, extras=((_SPIRE_POD, 19.0, "precast"),))   # OSM 25863, ~146 m with plant
_eb_tower("Pinnacle on the Park", 32.709728, -117.150778, 0.0, 40.0, 26.0, 143.0, "stucco", "balc", fl=3.1, bay=4.4, crown="step", ccol="paint", crown_h=6.0)                                   # OSM 25862, the real second tower
# ---- B05 ---------------------------------------------------------------------------------------------------------------------------
_eb_tower("The Mark", 32.711135, -117.156953, 90.0, 60.0, 22.0, 117.0, "stucco", "glass", fl=3.0, bay=4.8, crown="trellis", ccol="paint", every=1, crown_h=6.0, glass="glass")
_eb_tower("The Legend", 32.708651, -117.157859, 179.0, 32.0, 29.0, 85.0, "stone", "balc", fl=3.0, bay=4.4, ch=2.5, crown="cap", pod=7.0,
          extras=(([(-68.2, 10.7), (-60.7, 10.5), (-60.5, 22.6), (1.3, 22.5), (1.6, 14.5), (15.7, 14.2), (15.7, -14.4), (-5.9, -14.5), (-6.2, -29.1), (20.9, -29.6), (21.5, 31.7), (-68.3, 32.2)], 33.0, "precast"),))   # OSM 7898 podium
_eb_tower("Park & Market", 32.712258, -117.154413, 179.0, 56.0, 31.0, 110.0, "stucco", "glass", fl=3.1, bay=4.6, ch=2.0, crown="step", ccol="stone", pod=8.0, glass="glass")
_eb_tower("Shift Apartments", 32.710153, -117.149782, 1.0, 49.0, 38.0, 77.0, "paint", "balc", fl=3.0, bay=5.2, crown="trellis", ccol="metal", crown_h=5.0, pod=8.0)   # OSM 25831 podium stays OSM (the old 62x50 podium keep-out deleted it); default keep-out clears only the tower
_eb_tower("Saint Teresa of Calcutta Villa", 32.705725, -117.151576, 180.0, 45.0, 35.0, 52.0, "precast", "punched", fl=3.2, bay=4.8, crown="screen", ccol="roof", pod=6.0, crown_h=3.6)
_eb_tower("The Alexan", 32.708672, -117.152206, 0.0, 42.0, 29.0, 66.0, "stucco", "balc", fl=3.0, bay=4.6, crown="trellis", ccol="paint", pod=7.0, crown_h=5.5,
          extras=(([(27.9, 16.0), (-6.7, 14.5), (-6.7, 25.1), (52.0, 25.1), (51.5, 43.1), (48.5, 43.1), (48.5, 47.2), (-21.3, 46.7), (-20.8, -14.6), (28.4, -14.6)], 19.0, "precast"),))   # OSM 25833 podium
_eb_tower("Pinnacle Tower I", 32.714937, -117.154137, 90.0, 32.0, 25.0, 94.0, "stone", "balc", fl=3.0, bay=4.4, ch=2.0, crown="step", ccol="paint", pod=7.0, crown_h=6.5,
          extras=(([(17.6, 14.8), (-13.5, 14.3), (-13.5, 75.6), (-39.1, 75.6), (-39.1, -13.3), (18.1, -13.3)], 15.0, "precast"),))                                         # OSM 23019 podium (23020 is outside the keep-out and stays OSM)
