# emerald.py: Emerald Plaza (400-402 W Broadway; the Westin San Diego occupies its front towers), EIGHT hexagonal emerald-glass towers of differing height, placed on the true OSM
# hexagons (venue E/N below; OSM 4276/4296/4277 north row, 4275/4295/4311 middle, 4318/4322 south pair), 80 / 100 / 120 / 130 / 138 m, each capped by a hexagonal pyramid (or a
# stepped crown on the 80 m ones) whose apex is the real height (nothing above it). Water-facing (SW) mullions and spandrel rings only. Needs the _bq_* helpers from downtown_infill.py.
# Hero centre = bbox centre of the eight cells (E1408 N809, near 32.716302, -117.166951), axis 90, keep-out = that bbox + 1.5 m.
def emerald():
    L0, O0 = 32.709, -117.182
    ml = 6371000.0 * math.pi / 180; mo = ml * math.cos(math.radians(L0))
    r = 11.4; rot = math.pi / 2                                                              # pointy-top hexagons (vertical edges E and W), OSM area ~340 m2
    cells = [(1388.0, 783.5, 80.0, "step"), (1408.0, 785.0, 100.0, "pyr"), (1428.0, 783.5, 80.0, "step"),
             (1388.0, 818.0, 80.0, "step"), (1408.0, 818.0, 100.0, "pyr"), (1428.0, 818.0, 120.0, "pyr"),
             (1397.5, 835.0, 130.0, "pyr"), (1418.0, 835.0, 138.0, "pyr")]
    xs = [c[0] for c in cells]; ys = [c[1] for c in cells]
    E0, N0 = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    hx, hy = (max(xs) - min(xs)) / 2 + r * math.cos(math.radians(30)), (max(ys) - min(ys)) / 2 + r
    h = Hero("Emerald Plaza", L0 + N0 / ml, O0 + E0 / mo, 90.0, hx + 1.5, hy + 1.5)
    wd = _bq_dir(h, 235.0); thr = -0.35
    for ex, ny, H, style in cells:
        x, y = ex - E0, ny - N0
        ring = ngon(x, y, r, 6, rot)
        cap_h = 9.0 if style == "pyr" else 7.0
        top = H - cap_h
        h.prism("glass", ring, SK, top, top=False)
        h.prism("darkglass", ngon(x, y, r + 0.25, 6, rot), SK, 6.0, top=False)                # lobby glazing band
        _bq_ledge(h, "stone", ngon(x, y, r, 6, rot), 6.0, 7.2, 0.7, wd, thr, top=True)       # base cornice (bay side)
        _bq_piers(h, "metal", ring, 9.0, top, 3.8, 0.18, 0.18, wd, thr, 1.0)                  # vertical mullions, bay-facing walls only
        z = 11.0
        while z < top - 3.0:                                                                  # spandrel rings every ~4 floors
            heavy = int((z - 11.0) / 13.6) % 3 == 2
            _bq_ledge(h, "darkglass", ring, z, z + (1.5 if heavy else 0.7), 0.28 if heavy else 0.16, wd, thr, bottom=heavy)
            z += 13.6
        _bq_ledge(h, "stone", ring, top - 1.6, top, 0.35, wd, thr, top=True)                  # crown ring
        if style == "pyr":
            h.pyramid("glass", ngon(x, y, r * 0.97, 6, rot), top, H)
        else:                                                                                 # stepped crown: shoulder, drum, small pyramid (apex = H)
            h.prism("stone", ngon(x, y, r * 0.95, 6, rot), top, top + 0.6, top=True)
            h.prism("glass", ngon(x, y, r * 0.66, 6, rot), top + 0.6, top + 3.2, top=False)
            h.pyramid("glass", ngon(x, y, r * 0.66, 6, rot), top + 3.2, H)
