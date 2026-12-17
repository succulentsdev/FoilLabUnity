# navbase_sd.py: Naval Base San Diego finger piers (east shore, 32.69 .. 32.673 N, -117.138 .. -117.12 E): a wide plank/concrete deck per pier, long low
# ribbed-gable pier sheds with a dark door band on both long faces, and a few portal pier cranes. Far-field read only (seen from 0.5-3 km across the bay).
# exec'd into blender_sandiego_heroes.py. One hero per pier, on_water (z = 0 water line, deck top 2.7 m), local x along the pier toward the tip.
# Pier 3 and 4 use the real OSM ways (SanDiegoSetPieces.cs: 32.68296,-117.1277 -> 32.68079,-117.13128 and 32.6813,-117.12617 -> 32.67917,-117.12971).
# The other five are ESTIMATED from the DEM spits in Shots/MapAudit/tile_southbay_map.png (pixel -> lat/lon, +-15 m); building heights/widths are typical
# Navy pier values (shed eave 9 m, deck 2.7 m, crane 24 m), not surveyed. Backsides (the landward faces) are not modelled; shore-side buildings stay OSM.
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
    x0, x1 = -L / 2, L / 2
    h.box("concrete", x0, x1, -W / 2, W / 2, -1.5, DECK)                                   # the pier deck (12 tris)
    for s0, sl in sheds:
        a, b = x0 + s0, x0 + s0 + sl; hw = 7.0; z0 = DECK; ze = DECK + EAVE; zr = ze + RISE
        h.box("precast", a, b, -hw, hw, z0, ze, top=False)                                  # walls (8 tris)
        h.quad("roof", (a - .3, -hw - .4, ze), (b + .3, -hw - .4, ze), (b + .3, 0, zr), (a - .3, 0, zr))      # low gable, ribbed by the door band rhythm
        h.quad("roof", (b + .3, hw + .4, ze), (a - .3, hw + .4, ze), (a - .3, 0, zr), (b + .3, 0, zr))
        for xe, sg in ((a, -1), (b, 1)):                                                    # gable end triangles
            p = [(xe, -hw, ze), (xe, hw, ze), (xe, 0, zr)]
            h.poly("precast", p if sg > 0 else p[::-1])
        for sy in (-1, 1):                                                                  # dark roller-door band on both long faces
            yy = sy * (hw + 0.15)
            q = [(a + 4, yy, z0 + .3), (b - 4, yy, z0 + .3), (b - 4, yy, ze - 1.8), (a + 4, yy, ze - 1.8)]
            h.poly("darkglass", q if sy > 0 else q[::-1])
    for cp in cranes:                                                                       # portal pier crane straddling the deck
        x = x0 + cp; zt = DECK + 22.0
        for sy in (-1, 1): h.beam("steel", (x, sy * 8.0, DECK), (x, sy * 8.0, zt), 0.7)
        h.beam("steel", (x, -9.0, zt), (x, 9.0, zt), 0.8)
        h.beam("steel", (x, 6.0, zt), (x, 24.0, zt + 7.0), 0.55)                            # boom cantilevered out over the berth
        h.obox("concrete", x, -3.0, 0.0, 2.2, 2.2, zt + 0.8, zt + 4.5)                      # machinery house

for _i, _p in enumerate(_NB):
    _nb_pier(_i, *_p)
