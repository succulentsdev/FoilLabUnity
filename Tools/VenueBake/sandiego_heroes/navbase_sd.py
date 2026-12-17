# navbase_sd.py: Naval Base San Diego finger piers (east shore, 32.69 .. 32.673 N, -117.138 .. -117.12 E) plus the SHARED `_nv_*` helpers used by
# north_island.py (hangars) and north_island_shore.py (East Wharf, Commissary). exec order is alphabetical, so this file must load first; an isolated
# test build needs all three: SD_HERO_MODULES=navbase_sd.py,north_island.py,north_island_shore.py.
# Seen from 0.5-3 km across the bay, water-facing sides only. Per pier: wide concrete deck with a dark roadway lane, expansion joints and white edge
# stripes; curbs; a timber fender rail with rubber fender blocks and fender piles on both berths; bollards, quay light poles; crane rails; mooring
# dolphins at the tip; gangway towers; ribbed pier sheds in seeded bays (precast/concrete/stucco/paint tones) with pilasters, roll-up doors and
# personnel doors, standing-seam roof panel tones, ridge cap and ridge ventilators, gable-end louvres; portal pier cranes with rails, cabs, bracing.
# Layout, names, anchors, heading and keep-outs are unchanged from the original: the 7 piers, same shed/crane stations and shed height (eave 9 m).
# Pier 3 and 4 use the real OSM ways (SanDiegoSetPieces.cs: 32.68296,-117.1277 -> 32.68079,-117.13128 and 32.6813,-117.12617 -> 32.67917,-117.12971).
# The other five are ESTIMATED from the DEM spits in Shots/MapAudit/tile_southbay_map.png (+-15 m); heights/widths are typical Navy values, not surveyed.
import random as _nv_rnd

def _nv_f(h, g, pts, c):
    """Polygon wound so its normal points away from the interior point c (for convex pieces of a closed building)."""
    n = [0.0, 0.0, 0.0]
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    m = [sum(p[k] for p in pts) / len(pts) for k in range(3)]
    h.poly(g, pts if sum(n[k] * (m[k] - c[k]) for k in range(3)) >= 0 else pts[::-1])

def _nv_up(h, g, a, b, c, d):
    """Horizontal quad facing up."""
    n = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
    h.poly(g, [a, b, c, d] if n > 0 else [d, c, b, a])

def _nv_pil(h, g, P, a, b, w, d, z0, z1, c, s):
    """Pilaster standing proud of the wall at b (s = +-1 outward in b), centred at a: front + two sides."""
    _nv_f(h, g, [P(a - w, b + s * d, z0), P(a + w, b + s * d, z0), P(a + w, b + s * d, z1), P(a - w, b + s * d, z1)], c)
    for sa in (-1, 1):
        _nv_f(h, g, [P(a + sa * w, b, z0), P(a + sa * w, b + s * d, z0), P(a + sa * w, b + s * d, z1), P(a + sa * w, b, z1)], c)

def _nv_shed(h, P, ha, hb, zb, zg, eave, rise, seed, tones, roof_tones, doors, dh, leaf, door_sides, bay=11.0, panel=6.0, vents=0, pil_w=0.28,
             pil_d=0.14, ov=0.5, end_door=0.0, doorg=("darkglass", "darkglass"), band=True, plinth=True, pil_g=("concrete", "precast")):
    """Gabled shed in an inner frame (a along the ridge, b across); P(a, b, z) -> hero-local point. Walls run zb..eave, ground (door sill) is zg.
    doors = list of (a0, a1) openings on the door_sides faces, split into leaves ~`leaf` m wide alternating doorg. Returns the interior point."""
    rng = _nv_rnd.Random(seed)
    top = eave + rise
    c = P(0.0, 0.0, (zb + top) / 2)
    nb = max(1, int(round(2 * ha / bay))); edges = [-ha + 2 * ha * i / nb for i in range(nb + 1)]
    for sb in (-1, 1):                                                                    # long faces: seeded bay tones, pilasters, plinth, fascia
        for i in range(nb):
            _nv_f(h, rng.choice(tones), [P(edges[i], sb * hb, zb), P(edges[i + 1], sb * hb, zb), P(edges[i + 1], sb * hb, eave), P(edges[i], sb * hb, eave)], c)
        if plinth:
            _nv_f(h, "concrete", [P(-ha, sb * (hb + 0.05), zg), P(ha, sb * (hb + 0.05), zg), P(ha, sb * (hb + 0.05), zg + 1.1), P(-ha, sb * (hb + 0.05), zg + 1.1)], c)
        if pil_w > 0:
            for i in range(nb + 1):
                _nv_pil(h, pil_g[(i + seed) % 3 == 0], P, edges[i], sb * hb, pil_w, pil_d, zg, eave, c, sb)
        _nv_f(h, "paint", [P(-ha - ov, sb * (hb + ov), eave - 0.55), P(ha + ov, sb * (hb + ov), eave - 0.55), P(ha + ov, sb * (hb + ov), eave - 0.2),
                           P(-ha - ov, sb * (hb + ov), eave - 0.2)], c)
        if band:
            _nv_f(h, "steel", [P(-ha, sb * (hb + 0.07), eave - 1.7), P(ha, sb * (hb + 0.07), eave - 1.7), P(ha, sb * (hb + 0.07), eave - 1.1),
                               P(-ha, sb * (hb + 0.07), eave - 1.1)], c)
    for sa in (-1, 1):                                                                    # gable ends: wall, triangle, louvre, optional door
        g = rng.choice(tones)
        _nv_f(h, g, [P(sa * ha, -hb, zb), P(sa * ha, hb, zb), P(sa * ha, hb, eave), P(sa * ha, -hb, eave)], c)
        _nv_f(h, g, [P(sa * ha, -hb, eave), P(sa * ha, hb, eave), P(sa * ha, 0, top)], c)
        _nv_f(h, "darkglass", [P(sa * (ha + 0.06), -hb * 0.22, eave + rise * 0.18), P(sa * (ha + 0.06), hb * 0.22, eave + rise * 0.18),
                               P(sa * (ha + 0.06), 0, eave + rise * 0.62)], c)
        if end_door > 0:
            _nv_f(h, doorg[0], [P(sa * (ha + 0.06), -end_door / 2, zg + 0.2), P(sa * (ha + 0.06), end_door / 2, zg + 0.2),
                                P(sa * (ha + 0.06), end_door / 2, zg + dh), P(sa * (ha + 0.06), -end_door / 2, zg + dh)], c)
    for sb in (-1, 1):                                                                    # roof slopes in panel strips with tone variation
        npn = max(1, int(round(2 * (ha + ov) / panel))); pe = [-ha - ov + 2 * (ha + ov) * i / npn for i in range(npn + 1)]
        for i in range(npn):
            _nv_f(h, rng.choice(roof_tones), [P(pe[i], sb * (hb + ov), eave - 0.3), P(pe[i + 1], sb * (hb + ov), eave - 0.3), P(pe[i + 1], 0, top), P(pe[i], 0, top)], c)
    h.beam("steel", P(-ha - ov, 0, top + 0.05), P(ha + ov, 0, top + 0.05), 0.18)         # ridge cap
    for k in range(vents):                                                                # ridge ventilators: box + louvre faces
        a = -ha + 2 * ha * (k + 0.5) / vents
        vz0, vz1 = top - 0.1, top + 1.5
        h.prism("steel", [P(a - 1.6, -0.9, 0)[:2], P(a + 1.6, -0.9, 0)[:2], P(a + 1.6, 0.9, 0)[:2], P(a - 1.6, 0.9, 0)[:2]], vz0, vz1, top=True)
        for sb in (-1, 1):
            _nv_f(h, "darkglass", [P(a - 1.2, sb * 0.93, vz0 + 0.25), P(a + 1.2, sb * 0.93, vz0 + 0.25), P(a + 1.2, sb * 0.93, vz1 - 0.2), P(a - 1.2, sb * 0.93, vz1 - 0.2)], c)
    for sb in door_sides:                                                                 # doors: header, alternating leaves, jambs
        for a0, a1 in doors:
            nl = max(1, int(round((a1 - a0) / leaf))); w = (a1 - a0) / nl
            for k in range(nl):
                _nv_f(h, doorg[k % 2], [P(a0 + k * w + 0.12, sb * (hb + 0.1), zg + 0.2), P(a0 + (k + 1) * w - 0.12, sb * (hb + 0.1), zg + 0.2),
                                        P(a0 + (k + 1) * w - 0.12, sb * (hb + 0.1), zg + dh), P(a0 + k * w + 0.12, sb * (hb + 0.1), zg + dh)], c)
            _nv_f(h, "steel", [P(a0 - 0.3, sb * (hb + 0.12), zg + dh), P(a1 + 0.3, sb * (hb + 0.12), zg + dh), P(a1 + 0.3, sb * (hb + 0.12), zg + dh + 0.65),
                               P(a0 - 0.3, sb * (hb + 0.12), zg + dh + 0.65)], c)
            for aa in (a0 - 0.45, a1 + 0.45):
                _nv_f(h, "steel", [P(aa - 0.22, sb * (hb + 0.12), zg), P(aa + 0.22, sb * (hb + 0.12), zg), P(aa + 0.22, sb * (hb + 0.12), zg + dh + 0.65),
                                   P(aa - 0.22, sb * (hb + 0.12), zg + dh + 0.65)], c)
    return c

def _nv_bollard(h, x, y, yaw=0.0, z=0.0, tall=0.9):
    """Mooring bollard: stubby body + wider head, ~20 tris (tall < 0: one 10-tri block of height -tall)."""
    if tall < 0:   # simple single-block bollard (10 tris)
        h.obox("metal", x, y, yaw, 0.34, 0.34, z, z - tall)
        return
    h.obox("metal", x, y, yaw, 0.28, 0.28, z, z + tall * 0.75)
    h.obox("metal", x, y, yaw, 0.40, 0.40, z + tall * 0.75, z + tall)

def _nv_pole(h, x, y, z, ht, arm_dx, arm_dy):
    """Quay light pole: steel mast, arm and lamp head (~34 tris)."""
    h.beam("steel", (x, y, z), (x, y, z + ht), 0.14)
    h.beam("steel", (x, y, z + ht - 0.3), (x + arm_dx, y + arm_dy, z + ht + 0.15), 0.09)
    h.obox("steel", x + arm_dx, y + arm_dy, math.atan2(arm_dy, arm_dx) if (arm_dx or arm_dy) else 0.0, 0.7, 0.3, z + ht - 0.1, z + ht + 0.3)

def _nv_fender(h, x, y, sy, z0=-0.4, z1=1.9, w=0.5):
    """Rubber fender block on a face at y whose outward normal is sy (+-1) in y."""
    p = [(x - w, y, z0), (x + w, y, z0), (x + w, y, z1), (x - w, y, z1)]
    h.poly("metal", p if sy < 0 else p[::-1])

def _nv_crane(h, x, zd, ht=22.0, gauge=8.0, boom=18.0, reach=1, ox=0.0, oy=0.0, rot=0.0):
    """Portal pier crane straddling rails at y = +-gauge: legs, sills, top girders, X bracing, cab, machinery house, counterweight, boom + stay.
    Local x runs along the rails, local y across (boom toward +y for reach = 1); (ox, oy, rot) place it in the hero frame (default: unrotated)."""
    cs, sn = math.cos(rot), math.sin(rot)
    W = lambda u, v, z: (ox + cs * u - sn * v, oy + sn * u + cs * v, z)
    bm = lambda g, p, q, r: h.beam(g, W(*p), W(*q), r)
    bx = lambda g, u, v, hx, hy, z0, z1: h.obox(g, ox + cs * u - sn * v, oy + sn * u + cs * v, rot, hx, hy, z0, z1)
    zt = zd + ht
    for sy in (-1, 1):
        for dx in (-3.2, 3.2):
            bm("steel", (x + dx, sy * gauge, zd), (x + dx, sy * gauge, zt), 0.45)
        bm("steel", (x - 3.2, sy * gauge, zd + 0.9), (x + 3.2, sy * gauge, zd + 0.9), 0.4)
        bm("steel", (x - 3.2, sy * gauge, zd + 1.5), (x + 3.2, sy * gauge, zt - 1.5), 0.2)
        bm("steel", (x + 3.2, sy * gauge, zd + 1.5), (x - 3.2, sy * gauge, zt - 1.5), 0.2)
        bm("steel", (x - 3.2, sy * gauge, zt), (x + 3.2, sy * gauge, zt), 0.55)
    for dx in (-3.2, 3.2): bm("steel", (x + dx, -gauge, zt), (x + dx, gauge, zt), 0.7)
    bm("steel", (x, 0.0, zt + 0.5), (x, reach * (gauge + boom), zt + boom * 0.28), 0.5)
    bm("steel", (x, -gauge * 0.9 * reach, zt + 3.2), (x, reach * (gauge + boom * 0.55), zt + boom * 0.16), 0.2)
    bm("steel", (x, -gauge * 0.9 * reach, zt + 0.5), (x, -gauge * 0.9 * reach, zt + 3.2), 0.3)
    bx("concrete", x, -2.0 * reach, 2.4, 2.6, zt + 0.8, zt + 4.6)
    bx("darkglass", x + 2.5, 1.0 * reach, 0.6, 1.2, zt + 1.0, zt + 3.0)
    bx("steel", x, -gauge * 0.9 * reach, 1.4, 1.4, zt + 0.5, zt + 2.0)

# ---- Naval Base San Diego piers ----------------------------------------------------------------------------------------------------------
_NB = [  # (root lat, root lon, tip lat, tip lon, sheds as (start m from root, length m), crane positions m from root)
    (32.68480, -117.12790, 32.68285, -117.13370, [(60, 90)], [330]),                    # estimated, northernmost finger
    (32.68296, -117.12770, 32.68079, -117.13128, [(50, 80), (210, 70)], []),             # Pier 3 (OSM)
    (32.68130, -117.12617, 32.67917, -117.12971, [(40, 100)], [250]),                   # Pier 4 (OSM)
    (32.68020, -117.12475, 32.67840, -117.12760, [(50, 70)], [190]),                    # estimated
    (32.67825, -117.12385, 32.67720, -117.12700, [(40, 90), (180, 60)], []),            # estimated
    (32.67680, -117.12120, 32.67270, -117.12500, [(60, 80)], [220]),                    # estimated (long finger)
    (32.67540, -117.12100, 32.67410, -117.12470, [(50, 70)], []),                       # estimated
]

def _nb_pier(i, rla, rlo, tla, tlo, sheds, cranes, W=22.0, DECK=2.7, EAVE=9.0, RISE=1.8):
    mlat = 111320.0; mlon = 111320.0 * math.cos(math.radians(32.68))
    dx, dy = (tlo - rlo) * mlon, (tla - rla) * mlat; L = math.hypot(dx, dy)
    brg = math.degrees(math.atan2(dx, dy)) % 360.0
    h = Hero("NavBase San Diego Pier %d" % (i + 1), (rla + tla) / 2, (rlo + tlo) / 2, brg, L / 2 + 4.0, W / 2 + 14.0, on_water=True)
    rng = _nv_rnd.Random(9100 + i)
    x0, x1 = -L / 2, L / 2; hw = W / 2
    dn = 1.0 if i in (0, 2, 5) else 0.7                                                      # piers 1, 3, 6 (the tallest) get the full detail
    h.box("concrete", x0, x1, -hw, hw, -1.5, DECK)                                          # the pier deck
    zt = DECK + 0.02                                                                         # deck surface: roadway lane, edge stripes, curbs, rails, joints
    _nv_up(h, "deck", (x0 + 1, -5.2, zt), (x1 - 1, -5.2, zt), (x1 - 1, 5.2, zt), (x0 + 1, 5.2, zt))
    for sy in (-1, 1):
        _nv_up(h, "paint", (x0 + 1, sy * 5.2 - .12, zt + .01), (x1 - 1, sy * 5.2 - .12, zt + .01), (x1 - 1, sy * 5.2 + .12, zt + .01), (x0 + 1, sy * 5.2 + .12, zt + .01))
        h.box("concrete", x0, x1, sy * (hw - 0.45) - 0.22, sy * (hw - 0.45) + 0.22, DECK, DECK + 0.32)
        _nv_up(h, "steel", (x0 + 1, sy * 7.4 - .15, zt), (x1 - 1, sy * 7.4 - .15, zt), (x1 - 1, sy * 7.4 + .15, zt), (x0 + 1, sy * 7.4 + .15, zt))
    nj = int(L / 28.0)
    for k in range(1, nj):
        xj = x0 + L * k / nj
        _nv_up(h, "deck", (xj - .1, -hw + .5, zt + .005), (xj + .1, -hw + .5, zt + .005), (xj + .1, hw - .5, zt + .005), (xj - .1, hw - .5, zt + .005))
    for sy in (-1, 1):                                                                       # fendering: timber rail, rubber blocks, fender piles
        h.box("wood", x0, x1, min(sy * (hw + 0.5), sy * hw), max(sy * (hw + 0.5), sy * hw), 0.3, 1.1)
        nf = int(L / (10.0 / dn))
        for k in range(nf):
            _nv_fender(h, x0 + 2.5 + (L - 5.0) * (k + rng.random() * 0.3) / nf, sy * (hw + 0.5), sy)
        npl = int(L / (55.0 / dn))
        for k in range(npl):
            xf = x0 + 4.0 + (L - 8.0) * (k + 0.5) / npl
            h.box("wood", xf - .3, xf + .3, sy * (hw + 0.9) - .3, sy * (hw + 0.9) + .3, -1.5, DECK + 0.4)
    nbl = int(L / (40.0 / dn))                                                               # bollards and light poles
    for k in range(nbl):
        for sy in (-1, 1):
            _nv_bollard(h, x0 + 8.0 + (L - 16.0) * (k + 0.5 * (sy > 0)) / nbl, sy * (hw - 1.4), 0.0, DECK, -0.85)
    npo = int(L / 80.0)
    for k in range(npo):
        sy = -1 if k % 2 else 1
        _nv_pole(h, x0 + 14.0 + (L - 28.0) * k / max(1, npo - 1), sy * (hw - 1.0), DECK, 13.0, 0.0, -sy * 1.6)
    for sy in (-1, 1):                                                                       # tip: bollards, fenders, two mooring dolphins just off the end
        _nv_bollard(h, x1 - 1.2, sy * (hw - 1.6), 0.0, DECK)
        for k in range(2):
            q = [(x1 + .55, sy * (hw - 4.0 - k * 6.0) + .5, -0.4), (x1 + .55, sy * (hw - 4.0 - k * 6.0) - .5, -0.4),
                 (x1 + .55, sy * (hw - 4.0 - k * 6.0) - .5, 1.9), (x1 + .55, sy * (hw - 4.0 - k * 6.0) + .5, 1.9)]
            h.poly("metal", q)
        dxm, dym = x1 + 2.6, sy * 6.0
        for ox, oy in ((-.6, -.6), (.6, -.6), (0, .8)):
            h.box("wood", dxm + ox - .28, dxm + ox + .28, dym + oy - .28, dym + oy + .28, -1.5, 3.4)
        h.box("concrete", dxm - 1.1, dxm + 1.1, dym - 1.1, dym + 1.1, 3.2, 3.6)
        _nv_bollard(h, dxm, dym, 0.0, 3.6, 0.8)
    for k in range(2 if L > 330 else 1):                                                     # gangway towers: stair tower + walkway toward the berth
        xg = x0 + L * (0.3 + 0.35 * k); sy = 1 if (k + i) % 2 else -1
        h.obox("steel", xg, sy * (hw - 3.0), 0.0, 1.8, 1.8, DECK, DECK + 5.6)
        h.obox("concrete", xg, sy * (hw - 3.0), 0.0, 2.0, 2.0, DECK + 5.6, DECK + 6.0)
        h.beam("steel", (xg, sy * (hw - 3.0), DECK + 5.2), (xg + 6.0, sy * (hw + 8.0), DECK + 3.0), 0.5)
        h.beam("steel", (xg + 6.0, sy * (hw + 8.0), DECK + 3.0), (xg + 6.0, sy * (hw + 8.0), -1.0), 0.25)
    for si, (s0, sl) in enumerate(sheds):                                                    # ribbed pier sheds
        xc = x0 + s0 + sl / 2; hl = sl / 2
        nd = max(1, int((sl - 16) // 14))
        doors = [(-hl + 8 + k * (sl - 16) / nd + 1.0, -hl + 8 + (k + 1) * (sl - 16) / nd - 1.0) for k in range(nd)]
        _nv_shed(h, (lambda a, b, z, xc=xc: (xc + a, b, z)), hl, 7.0, DECK, DECK, EAVE, RISE, 700 + i * 13 + si,
                 ("precast", "precast", "concrete", "stucco", "paint"), ("roof", "roof", "steel", "roof", "concrete"), doors, 5.6, 5.0, (-1, 1),
                 bay=14.0, panel=7.0, vents=max(2, int(sl // 30)), end_door=3.6)
    for cp in cranes: _nv_crane(h, x0 + cp, DECK, 22.0, 7.4, 18.0, 1)                        # portal cranes on the rails

for _i, _p in enumerate(_NB):
    _nb_pier(_i, *_p)
