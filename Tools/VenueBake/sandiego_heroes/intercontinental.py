# InterContinental San Diego (BRIC phase two on the old Lane Field, 901 Bayfront Ct; John Portman & Associates, 2018). A 19-storey
# east-west slab on the Broadway edge of the block, dark metal-and-glass curtain wall, on a two-level ballroom podium that fills the
# block to the north and west. The rooftop bar storey is set back from the north (open event terrace).
# OSM: tower part way 935112655 (19 levels; skyline row 4267, 70 m), podium part way 935112654 (2 levels; skyline row 3999).
# Reference frames: sandiegodowntownaerialoldsailingshiptomidwayPOV 73-75 (from the NW: long dark-teal north face, light strip at the
# east end), 997-1046 (from the SW along Broadway: dark west end, lighter south face).
# Frame: heading 90 (x east, y north). Plans below are in the tower-centroid frame (32.716126, -117.171828); the hero anchor sits 4 m
# west and 22 m north of it, the middle of the tower + podium, so the keep-out stays tight.
def intercontinental():
    h = Hero("InterContinental San Diego", 32.716324, -117.171871, 90.0, 60.0, 41.0)
    T = lambda ring: [(x + 4.0, y - 22.0) for x, y in ring]
    zp, zt, zr = 10.5, 62.0, 66.0                     # podium roof, terrace level, rooftop-bar roof
    podium = T([(-49, -12), (-39, -12), (-39, -7), (48, -7), (48, 52), (-29, 56), (-44, 52), (-46, 9), (-57, 7), (-57, 2)])
    h.prism("darkglass", podium, SK, 5.0, top=False)  # street-level shops and lobby glazing
    h.prism("metal", podium, 5.0, zp, top_g="roof")   # ballroom level, dark metal panels
    # the slab: west fin, an 8 m slot in the south face, the notched south-east corner
    tower = T([(-33, 14), (-33, 5), (-39, 5), (-39, -7), (-12, -7), (-12, -2), (-4, -2), (-4, -7), (40, -7), (40, -3), (48, -3), (48, 14)])
    h.prism("glass", tower, zp, zt, top_g="roof")
    top = T([(-39, -7), (-12, -7), (-12, -2), (-4, -2), (-4, -7), (40, -7), (40, -3), (48, -3), (48, 6), (-33, 6), (-33, 5), (-39, 5)])
    h.prism("glass", top, zt, zr)
    h.prism("metal", scale(top, 1.004), zr, zr + 1.2, top_g="roof")          # dark crown band
    x0, x1 = T([(-33, 14)])[0][0], T([(48, 14)])[0][0]
    h.box("metal", x0, x1, -8.6, -8.0, zt, zt + 1.2)                          # terrace parapet on the north edge
    # the dark metal blade at the west end rises above the roof; a light service strip on the east end
    (bx0, by0), (bx1, by1) = T([(-39.4, -7.4), (-32.8, 5.4)])
    h.box("metal", bx0, bx1, by0, by1, zp, 70.0)                              # (reads dark in both the NW and SW frames)
    (ex0, ey0), (ex1, ey1) = T([(47.6, 2.0), (48.5, 12.0)])
    h.box("concrete", ex0, ex1, ey0, ey1, zp, zt + 1.4)
    (mx0, my0), (mx1, my1) = T([(6, -4), (22, 3)])
    h.box("metal", mx0, mx1, my0, my1, zr + 1.2, zr + 3.2)                    # rooftop plant

intercontinental()
