# emerald.py: Emerald Plaza (402 W Broadway), six cylindrical emerald-glass towers of differing height on a shared low base, each capped by a cone or stepped dome
# with a spire. Quality pass: 16-sided glass drums (group "glass" carries the emerald green via the facade projection; no green-specific group exists, see caveat)
# with darkglass spandrel rings every ~3 floors on the water-facing half, vertical mullion fins, heavier mechanical rings, a lit crown ring, faceted cones with
# ribs, braced spires, and a colonnaded stone base. Needs the _bq_* helpers from downtown_infill.py. Same anchor / keep-out / max height (136 m).
def emerald():
    h = Hero("Emerald Plaza", 32.716233, -117.165043, 0.0, 42.0, 24.0)
    r = 7.8; N = 14; rnd = _bq_random.Random(51); wd = _bq_dir(h, 235.0); thr = -0.35
    cells = [(-25, -6, 76, "dome"), (-9, -6, 112, "cone"), (7, -6, 136, "cone"), (23, -6, 100, "dome"), (-1, 8, 124, "cone"), (15, 8, 118, "dome")]
    for x, y, H, style in cells:
        ring = ngon(x, y, r, N, 0.0)
        cap_h = 11.0 if style == "cone" else 8.0
        top = H - cap_h - 5.0
        h.prism("glass", ring, SK, top, top=False)
        _bq_piers(h, "metal", ring, 9.0, top, 3.6, 0.18, 0.18, wd, thr, 1.0)              # vertical mullions on the water-facing half
        z = 11.0
        while z < top - 3.0:                                                              # spandrel rings every ~3 floors
            heavy = int((z - 11.0) / 13.6) % 3 == 2
            _bq_ledge(h, "darkglass", ring, z, z + (1.5 if heavy else 0.7), 0.28 if heavy else 0.16, wd, thr, bottom=heavy)
            z += 13.6
        _bq_ledge(h, "stone", ring, top - 1.8, top, 0.35, None, top=True)                   # crown ring
        if style == "cone":
            h.pyramid("glass", ngon(x, y, r * 0.97, N, 0.0), top, top + cap_h)
            for k in range(0, N, 7):      # cone ribs
                a = 2 * math.pi * k / N; h.beam("metal", (x + r * 0.97 * math.cos(a), y + r * 0.97 * math.sin(a), top), (x, y, top + cap_h), 0.1)
        else:                            # stepped dome: drum, shoulder, cone
            h.prism("glass", ngon(x, y, r * 0.92, N, 0.0), top, top + 3.0, top=False)
            h.prism("stone", ngon(x, y, r * 0.95, N, 0.0), top + 2.4, top + 3.0, top=True)
            h.prism("glass", ngon(x, y, r * 0.66, N, 0.0), top + 3.0, top + 5.5, top=False)
            h.pyramid("glass", ngon(x, y, r * 0.66, N, 0.0), top + 5.5, top + cap_h)
        h.beam("metal", (x, y, top + cap_h - 0.5), (x, y, H), 0.22)
        _bq_mast(h, x, y, H - 3.0, 2.5, 1.0)
    h.box("stone", -36, 38, -17, 19, SK, 8.0, top=True)                                       # the shared base
    h.box("darkglass", -35.5, 37.5, -17.3, 19.3, 2.0, 5.5, top=False)                         # lobby glazing band
    base = rect(37, 18, 1, 1)
    _bq_piers(h, "stone", base, 0.0, 8.0, 4.0, 0.9, 0.6, wd, -0.2, 6.0, margin=0.5)           # colonnade
    _bq_ledge(h, "stone", base, 7.0, 8.0, 0.5, wd, -0.2, top=True)
