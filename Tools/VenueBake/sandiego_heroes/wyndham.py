# Wyndham San Diego Bayside (1355 N Harbor Dr, opened 1960s as the Holiday Inn on the Bay; 600 rooms, "14 stories"). Two parallel
# north-south slabs facing the bay: cream precast with continuous dark ribbon windows, a tan stair/lift spine in the middle of each
# long face that rises above the roof, a penthouse on the north half, blue-painted blank south end walls. In front, along Harbor Dr:
# a low 4-storey wing, the lobby link, a two-storey red-tiled restaurant, a one-storey canopy wing and, behind, a low parking deck.
# OSM (2026): North tower part 458903472 (12 levels, row 4236), South tower 194277129 (13 levels, row 4243), west wing part 458903474
# (5 levels, row 4131), site building 194277130 (row 3059, a 40 m box over the whole lot), 194277131 (row 3056), 194277128 (row 3057),
# 28534602 (row 3058, inside the hotel's tourism=hotel area 487080516).
# Reference frames: sandiegodowntownaerialoldsailingshiptomidwayPOV 413-414 (from the WNW) and 997 (from the SW).
# Frame: heading 0 (x north, y west, so the bay faces look +y). Plans are noted as (E, N) metres from the north tower's centroid
# (32.719342, -117.171931); local x = N + 63, y = -(E + 35).
def wyndham():
    h = Hero("Wyndham San Diego Bayside", 32.718775, -117.172305, 0.0, 109.0, 57.0)
    L = lambda E, N: (N + 63.0, -(E + 35.0))

    def wall(g, a, b, z0, z1):   # vertical quad, outside on the right of a -> b (as in a CCW ring)
        h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1))

    def slab(x0, x1, ye, yw, floors, ph_x):
        """Slab x0..x1 (south..north), east face y = ye, bay face y = yw; ribbon windows on the bay face."""
        zl, p = 5.0, 2.95
        zr = zl + floors * p
        SW, NW, NE, SE = (x0, yw), (x1, yw), (x1, ye), (x0, ye)
        wall("darkglass", NW, SW, SK, zr)        # glazing behind the spandrels (lobby glass at the bottom)
        wall("precast", SE, NE, SK, zr)          # the city face: punched-window precast
        wall("stone", NE, NW, SK, zr)            # blank north end
        wall("steel", SW, SE, SK, zr)            # the blue-painted south end
        d = 0.35
        for k in range(floors):                  # cream spandrel bands, proud of the glass
            z0 = zl + k * p; z1 = z0 + 1.15
            a, b = (x1, yw + d), (x0, yw + d)
            wall("stone", a, b, z0, z1)
            h.quad("stone", (x1, yw, z1), (x1, yw + d, z1), (x0, yw + d, z1), (x0, yw, z1))   # sill top
            h.quad("stone", (x0, yw, z0), (x0, yw + d, z0), (x1, yw + d, z0), (x1, yw, z0))   # soffit
        h.prism("stone", rect((x1 - x0) / 2 + 0.3, (yw - ye) / 2 + 0.45, (x0 + x1) / 2, (ye + yw) / 2), zr, zr + 1.0, top_g="roof")   # parapet and roof
        xm = (x0 + x1) / 2
        h.box("stone", xm - 3.0, xm + 3.0, ye - 1.2, yw + 1.5, SK, zr + 4.2)      # the stair / lift spine
        h.box("stone", ph_x[0], ph_x[1], ye + 3.0, yw - 3.0, zr + 1.0, zr + 3.8)  # penthouse on the north half
        return zr

    # North tower: E -11..11, N -28..28; South tower: E -61..-39, N -152..-112
    (nx0, nyw), (nx1, nye) = L(-11, -28), L(11, 28)
    slab(nx0, nx1, nye, nyw, 12, (66.0, 84.0))
    (sx0, syw), (sx1, sye) = L(-61, -152), L(-39, -112)
    slab(sx0, sx1, sye, syw, 13, (-66.0, -53.0))

    # the bent four-storey wing on Harbor Dr (OSM part 458903474, a shallow chevron)
    wing = [L(-46.4, 32.4), L(-67.4, 31.4), L(-61.4, -0.6), L(-67.4, -35.6), L(-46.4, -35.6), L(-42.4, 0.4)]
    h.prism("precast", wing, SK, 13.6, top=False)
    h.prism("concrete", scale(wing, 1.012), 13.6, 14.8, top_g="roof")
    # lobby link between wing and north tower, porte-cochere lobe to the south of it
    h.prism("concrete", rect(20.5, 15.75, 77.5, -7.75), SK, 6.5, top_g="roof")
    h.prism("concrete", rect(14.5, 10.0, 24.5, -13.0), SK, 5.0, top_g="roof")
    # one-storey canopy wing in front of the south tower (OSM 194277131)
    h.prism("precast", rect(27.5, 9.5, -66.5, 37.5), SK, 6.0, top_g="roof")
    # two-storey restaurant with a red-tile hip roof (OSM 194277128)
    h.box("stucco", -30.0, -3.0, 18.0, 47.0, SK, 8.0, top=False)
    hip(h, -30.0, -3.0, 18.0, 47.0, 8.0, 12.0, 0.8)
    # three-level parking deck behind the south tower (OSM 28534602, round ramp end to the south)
    deck = [(dy - 66.8, -(dx + 19.7)) for dx, dy in ((-21, 65), (18, 65), (18, -21), (10, -26), (6, -31), (1, -34), (-6, -33), (-12, -29), (-15, -22), (-20, -22))]
    h.prism("concrete", deck, SK, 10.5, top_g="roof")
    for z in (1.2, 4.6, 8.0):   # open deck slots on the bay side
        wall("darkglass", (-1.8, 1.35), (-80.0, 0.45), z, z + 1.8)

wyndham()
