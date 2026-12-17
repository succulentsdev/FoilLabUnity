# harborclub.py: Harbor Club West/East (130 m residential twins). Quality pass: cream concrete body with a balcony slab at every floor on the water-facing
# faces (slab edge + glass railing), dark window bays between deep cream fins, corner pilasters, a retail/garage podium with pilasters, a stepped crown with a
# screen wall, louvred mechanical penthouse and a mast. Needs the _bq_* helpers from downtown_infill.py. Redefines harbor_club().
def harbor_club(name, lat, lon, axis, L, W, H):
    h = Hero(name, lat, lon, axis, L / 2 + 7, W / 2 + 7)
    hx, hy = L / 2, W / 2
    c = min(hx, hy) * 0.42
    top = H * 0.93; pod = 11.0
    rnd = _bq_random.Random(41 + int(L)); wd = _bq_dir(h, 215.0); thr = -0.1
    shaft = chamfer(hx, hy, c); pr = chamfer(hx + 1.5, hy + 1.5, c)
    # podium: stone base, dark glazed retail ring between pilasters, cornice
    h.prism("stone", pr, SK, pod)
    h.prism("window", chamfer(hx + 1.7, hy + 1.7, c), 3.0, 8.0, top=False)
    _bq_piers(h, "stone", pr, 0.0, pod, 3.6, 0.8, 0.6, wd, thr, 6.0, margin=0.5)
    h.prism("stone", chamfer(hx + 1.8, hy + 1.8, c), pod, pod + 0.8)
    # tower: dark recessed window wall, cream fins between window bays, a balcony slab every floor, seeded glass tints
    h.prism("window", shaft, pod, top, top=False)
    fl = 3.3
    _bq_piers(h, "sand", shaft, pod + 0.8, top, 3.3, 0.7, 0.55, wd, thr, 6.0, margin=0.0)
    _bq_tint(h, "darkglass", shaft, pod + 1.0, top - 1.0, 3.3, fl, 0.2, rnd, 0.06, 0.7, wd, thr, 0.0, 6.0)
    z = pod + 1.0; k = 0
    while z + 1.2 < top - 1.5:
        _bq_ledge(h, "sand", shaft, z, z + 0.3, 1.1, wd, thr, minlen=6.0)                                   # balcony slab
        if k % 3 != 2:   # glass railing on most floors (a few open for rhythm)
            _bq_ledge(h, "glass", shaft, z + 0.3, z + 1.2, 1.1, wd, thr, bottom=False, minlen=6.0)
        z += fl; k += 1
    # corner pilasters rising past the slabs
    for sx in (-1, 1):
        for sy in (-1, 1):
            h.box("sand", sx * hx - 0.9 if sx > 0 else sx * hx - 0.5, sx * hx + 0.5 if sx > 0 else sx * hx + 0.9, sy * (hy - c) - 0.5, sy * (hy - c) + 0.5, pod, top + 1.0, top=False)
    # crown: parapet cap, stepped lighter screen wall with openings, louvred plant box, mast
    h.prism("stone", chamfer(hx + 0.5, hy + 0.5, c), top, top + 1.4)
    sc = chamfer(hx * 0.78, hy * 0.74, c * 0.8)
    h.prism("sand", sc, top + 1.4, H - 2.0)
    _bq_piers(h, "stone", sc, top + 1.4, H - 2.0, 3.0, 0.5, 0.3, None, 0.0, 4.0)
    h.prism("stone", chamfer(hx * 0.8, hy * 0.76, c * 0.8), H - 2.0, H - 1.0)
    h.box("roof", -hx * 0.4, hx * 0.4, -hy * 0.35, hy * 0.35, H - 1.0, H + 2.0)
    for sy in (-1, 1): h.box("darkglass", -hx * 0.3, hx * 0.3, sy * hy * 0.35 - 0.05, sy * hy * 0.35 + 0.05 * sy, H - 0.4, H + 1.6, top=False)
    h.box("metal", hx * 0.1, hx * 0.3, -hy * 0.15, hy * 0.15, H + 2.0, H + 3.5)
    _bq_mast(h, hx * 0.2, 0.0, H + 3.5, 5.0, 1.4)
