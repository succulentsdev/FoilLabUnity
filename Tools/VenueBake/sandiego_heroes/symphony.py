# symphony.py: Symphony Towers (750 B St), 152 m / 34 floors, a stone-and-glass tower over a stone base, stepped lit crown, rooftop helipad (Wikipedia).
# Quality pass: recessed dark glazing behind deep stone piers (long faces) and fins (ends), a ledge every ~4 floors plus heavier mechanical bands, chunky
# notched corner piers, a colonnaded podium with a deep cornice, a stepped crown with corner finials, a glass lantern, a pyramid with a spire and a
# rooftop plant. Water-facing faces carry the detail. Needs the _bq_* helpers from downtown_infill.py. Same anchor / heading / keep-out / height.
def symphony():
    h = Hero("Symphony Towers", 32.718056, -117.157854, 90.0, 41.0, 24.0)
    H, hx, hy = 152.0, 32.0, 15.0
    top = H * 0.80; rnd = _bq_random.Random(31); wd = _bq_dir(h, 255.0); thr = -0.2
    body = rect(hx, hy)
    h.prism("darkglass", body, SK, top, top=False)                       # recessed glazing body
    for sx in (-1, 1):   # corner piers: chunky L-shaped masses with a notch, a little proud
        for sy in (-1, 1):
            h.box("stone", sx * hx - 2.4, sx * hx + 2.4, sy * hy - 2.4, sy * hy + 2.4, SK, top + 1.0)
            h.box("stone", sx * (hx + 0.6) - 0.5, sx * (hx + 0.6) + 0.5, sy * (hy - 3.4) - 0.5, sy * (hy - 3.4) + 0.5, 9.0, top, top=False)
    runs = ((9.0, 52.0), (55.0, 100.0), (103.0, top))
    for ra, rb in runs:
        _bq_piers(h, "stone", body, ra, rb, 3.2, 1.0, 0.8, wd, thr, 5.0, margin=2.6)
        _bq_tint(h, "glass", body, ra + 0.4, rb - 0.4, 3.2, 8.5, 0.25, rnd, 0.07, 1.0, wd, thr, 2.6, 5.0)
        z = ra + 8.4
        while z < rb - 2.0: _bq_ledge(h, "stone", body, z, z + 0.5, 0.45, wd, thr); z += 8.4
    for zb in (53.5, 101.5):    # mechanical floors: a heavy stone band with a dark louvre strip
        _bq_ledge(h, "stone", body, zb - 1.5, zb + 1.5, 0.9, None, bottom=True, top=True)
        _bq_ledge(h, "darkglass", body, zb - 0.6, zb + 0.6, 0.95, wd, thr, bottom=False)
    # podium: dark lobby glazing between deep pilasters, a stone cornice
    pod = rect(hx + 6, hy + 6)
    h.prism("stone", pod, SK, 8.0)
    for sy in (-1, 1): h.box("darkglass", -hx + 3, hx - 3, sy * (hy + 6.1) - 0.1, sy * (hy + 6.1) + 0.1, 1.5, 7.0, top=False)
    _bq_piers(h, "stone", pod, 0.0, 8.0, 4.0, 1.0, 0.7, wd, thr, 8.0, margin=0.6)
    h.box("stone", -hx - 6.8, hx + 6.8, -hy - 6.8, hy + 6.8, 8.0, 8.9)   # podium cornice
    _bq_ledge(h, "stone", rect(hx + 6.8, hy + 6.8), 7.0, 8.0, 0.35, wd, thr)
    # stepped crown: a deep cornice, then glass/stone tiers narrowing with fins, corner finials on the first tier
    _bq_ledge(h, "stone", body, top, top + 1.4, 0.8, None, top=True)
    h.box("stone", -hx - 0.8, hx + 0.8, -hy - 0.8, hy + 0.8, top, top + 1.4, top=False)
    z, ax, ay = top + 1.4, hx - 1.0, hy - 1.0
    for k in range(4):
        ax -= 4.0; ay -= 2.0; zn = z + (5.0 if k % 2 == 0 else 3.2)
        t_ = rect(ax, ay)
        h.prism("darkglass" if k % 2 == 0 else "stone", t_, z, zn, top=(k % 2 == 1), top_g="roof")
        if k % 2 == 0: _bq_piers(h, "stone", t_, z, zn, 3.0, 0.7, 0.4, None, 0.0, 4.0, margin=0.0)
        if k == 0:
            for sx in (-1, 1):
                for sy in (-1, 1):
                    q = (sx * (ax - 1.0), sy * (ay - 1.0))
                    h.box("stone", q[0] - 1.0, q[0] + 1.0, q[1] - 1.0, q[1] + 1.0, zn, zn + 5.0)
                    h.pyramid("metal", rect(0.9, 0.9, q[0], q[1]), zn + 5.0, zn + 7.5)
        z = zn
    h.prism("glass", rect(ax, ay), z, z + 5.0, top=False)   # the lit lantern
    _bq_piers(h, "metal", rect(ax, ay), z, z + 5.0, 3.0, 0.25, 0.25, None, 0.0, 3.0)
    z += 5.0
    h.box("stone", -ax - 0.5, ax + 0.5, -ay - 0.5, ay + 0.5, z, z + 0.8)
    z += 0.8
    h.pyramid("metal", rect(ax * 0.9, ay * 0.9), z, H - 8.0)
    h.beam("metal", (0, 0, H - 8.5), (0, 0, H), 0.25)   # spire to the original height
    _bq_mast(h, 0.0, 0.0, H - 4.0, 3.5, 1.4)
