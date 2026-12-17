# One America Plaza (600 W Broadway, 500 ft, Helmut Jahn 1991): an obelisk-shaped tower, 34 floors, topped like the tip of a Phillips screwdriver
# (a cross-gabled pyramid; Wikipedia). Quality pass: the shaft is a recessed dark curtain with deep pale precast piers, floor-edge ledges, glass
# chamfered corners, mechanical bands and seeded glass tints on the water-facing faces; stepped crown with a lit lantern, cross-gable roof and a
# braced mast. Needs the _bq_* helpers from downtown_infill.py (exec'd first). Same anchor / heading / keep-out / height as before.
def one_america():
    h = Hero("One America Plaza", 32.716142, -117.168699, 0.0, 33.0, 30.0)
    H = 152.0; Hs = H * 0.74; rnd = _bq_random.Random(21); wd = _bq_dir(h)
    shaft = chamfer(21, 21, 6.5)
    # podium: stone base, dark lobby glazing between deep pilasters, a slim cornice
    h.prism("stone", chamfer(30, 26, 6), SK, 12.0)
    for sy in (-1, 1):
        h.quad("darkglass", (-22, sy * 26.08, 2.0), (22, sy * 26.08, 2.0), (22, sy * 26.08, 9.5), (-22, sy * 26.08, 9.5)) if sy > 0 else \
        h.quad("darkglass", (22, -26.08, 2.0), (-22, -26.08, 2.0), (-22, -26.08, 9.5), (22, -26.08, 9.5))
    _bq_piers(h, "stone", chamfer(30, 26, 6), 0.0, 12.0, 5.5, 1.1, 0.6, wd, -0.1, 6.0)
    _bq_ledge(h, "stone", chamfer(30, 26, 6), 11.0, 12.0, 0.8, wd, -0.1, top=True)
    # shaft: dark recessed body, glass chamfered corners, deep piers in three runs split by sky-lobby / mechanical bands
    h.prism("darkglass", shaft, 12.0, Hs, top=False)
    runs = ((12.0, 52.0), (55.0, 96.0), (99.0, Hs))
    for ra, rb in runs:
        _bq_piers(h, "precast", [p for p in shaft], ra, rb, 4.8, 1.9, 0.9, wd, -0.1, 12.0, margin=1.0)      # main faces only (chamfers are < 12 m)
        _bq_tint(h, "glass", shaft, ra + 0.5, rb - 0.5, 4.8, 8.4, 0.22, rnd, 0.07, 1.9, wd, -0.1, 1.0, 12.0)
        z = ra + 4.2
        while z < rb - 1.0: _bq_ledge(h, "precast", shaft, z, z + 0.35, 0.3, wd, -0.1, minlen=12.0); z += 4.2
        for a, b, L, t, n, i in _bq_edges(shaft, wd, -0.1, 0.0):   # glass corners: continuous glass strip with slim mullions
            if L > 12.0: continue
            _bq_fin(h, "glass", a, t, n, 0.4, L - 0.4, 0.12, ra, rb)
            for u in (L * 0.33, L * 0.66): _bq_fin(h, "metal", a, t, n, u - 0.08, u + 0.08, 0.22, ra, rb)
    for zb, zh in ((53.5, 3.0), (97.5, 3.0)):   # pale mechanical / sky-lobby bands wrap the whole shaft, with a dark louvre strip in the middle
        _bq_ledge(h, "precast", shaft, zb - zh / 2, zb + zh / 2, 0.55, None, bottom=True, top=True)
        _bq_ledge(h, "darkglass", shaft, zb - 0.6, zb + 0.6, 0.6, None, bottom=False)
    # crown: two setbacks, a lit lantern, the Phillips-tip cross gable and a braced mast
    _bq_ledge(h, "stone", shaft, Hs, Hs + 1.4, 0.6, None, top=True)
    h.prism("precast", chamfer(21.6, 21.6, 6.8), Hs, Hs + 1.2, top=False)
    c1 = chamfer(18, 18, 6.0)
    h.prism("darkglass", c1, Hs + 1.2, H * 0.86, top=False)
    _bq_piers(h, "precast", c1, Hs + 1.4, H * 0.86, 3.0, 1.3, 0.6, wd, -0.1, 10.0, margin=0.8)
    for a, b, L, t, n, i in _bq_edges(c1, None, 0.0, 0.0):
        if L < 10.0: _bq_fin(h, "glass", a, t, n, 0.3, L - 0.3, 0.1, Hs + 1.4, H * 0.86)
    top1 = H * 0.86
    _bq_ledge(h, "stone", c1, top1 - 1.0, top1 + 1.2, 0.5, None, top=True)
    h.prism("glass", chamfer(14, 14, 5.0), top1 + 1.2, H * 0.90, top=False)
    c2 = chamfer(14, 14, 5.0)
    _bq_piers(h, "metal", c2, top1 + 1.2, H * 0.90, 2.4, 0.3, 0.3, None, 0.0, 6.0, margin=0.0)
    z2 = H * 0.90
    h.prism("precast", chamfer(14.6, 14.6, 5.2), z2, z2 + 0.9, top=True)
    rh = H - z2 - 0.9; z2 += 0.9
    ang = (0.0, math.pi / 2)    # cross gable: two crossing ridges read as the screwdriver-tip notches
    for a_ in ang: _bq_gable(h, "paint", 0.0, 0.0, a_, 7.3, 7.3, z2, H - 0.5)
    for sx in (-1, 1):
        for sy in (-1, 1): h.pyramid("paint", rect(1.2, 1.2, sx * 5.8, sy * 5.8), z2, z2 + rh * 0.45)   # corner hips under the gables
    h.box("metal", -0.6, 0.6, -0.6, 0.6, H - 0.6, H + 0.2)
    _bq_mast(h, 0.0, 0.0, H, 9.0, 1.8)
