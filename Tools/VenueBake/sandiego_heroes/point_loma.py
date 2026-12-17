# point_loma.py: the two Point Loma lighthouses seen from the bay mouth / channel (2-5 km: a white tower on the ridge, an iron frame at the water).
# Old Point Loma Lighthouse (1855): Cape Cod keeper's house (sandstone, two storeys, hipped/gable shingle roof) with a short square whitewashed tower
# rising through the roof, gallery and glazed lantern; 129 m (422 ft) above the sea on the ridge (32.6722,-117.2409; 46 ft tower). Hero z=0 = local ground.
# New Point Loma Light (1891): a 70 ft white skeletal iron tower with lantern, at the waterline below the cliff (32.6650,-117.2425), keeper's shed at its foot.
# Coordinates are those already used in VenueProps.SanDiego (~+-30 m). INTEGRATOR: VenueProps.SanDiego() also builds crude versions of both; drop them
# (or keep this hero and skip that block) to avoid doubling. Budget ~500 tris. Heading 90: x east (bay side), y north.
def old_point_loma():
    h = Hero("Old Point Loma Lighthouse", 32.6722, -117.2409, 90.0, 14.0, 12.0)
    x0, x1, y0, y1 = -5.5, 5.5, -4.0, 4.0
    h.box("stone", x0, x1, y0, y1, SK, 3.6, top=False)
    h.box("stucco", x0, x1, y0, y1, 3.6, 6.8, top=False)
    h.box("stone", x0 - 0.2, x1 + 0.2, y0 - 0.2, y1 + 0.2, 3.5, 3.75, top=False)      # string course
    gable(h, x0, x1, y0, y1, 6.8, 9.6, along="y", wall="stucco", g="roof", over=0.7)
    for z0, z1 in ((0.9, 2.7), (4.1, 5.9)):                                              # sash windows, bay (east) face + north face
        side_windows(h, y0, y1, x1, z0, z1, 3, 1, margin=0.9, gap=1.0)
        shopfront(h, x0, x1, y1, z0, z1, 4, margin=0.9, gap=1.0, face=1)
    h.box("wood", 1.2, 3.0, y0 - 1.2, y0, SK, 2.7, top=True)                              # entry porch hood
    h.box("stone", -5.0, -3.8, -1.0, 1.0, 8.0, 12.0)                                      # chimney
    # the tower: square whitewashed shaft through the ridge (centre x -0.5), taper, gallery, lantern
    tc = (0.0, 0.0)
    h.prism("paint", scale(rect(1.9, 1.9), 1.0), 6.0, 11.6, top=False)
    h.prism("paint", scale(rect(1.7, 1.7), 1.0), 11.6, 13.4, top=False)
    h.box("metal", -2.3, 2.3, -2.3, 2.3, 13.2, 13.6)                                      # gallery deck
    for a in range(4):                                                                    # gallery railing posts/rail as thin dark band
        pass
    h.prism("metal", [(-2.3, -2.3), (2.3, -2.3), (2.3, 2.3), (-2.3, 2.3)], 13.6, 14.1, top=False)
    h.prism("darkglass", ngon(0, 0, 1.25, 8, 0.39), 13.6, 16.0, top=False)                # lantern glazing
    h.prism("metal", ngon(0, 0, 1.4, 8, 0.39), 16.0, 16.4)
    h.pyramid("metal", ngon(0, 0, 1.4, 8, 0.39), 16.4, 17.6)
    h.box("metal", -0.12, 0.12, -0.12, 0.12, 17.6, 18.6)                                  # vane

def new_point_loma():
    h = Hero("New Point Loma Lighthouse", 32.6650, -117.2425, 90.0, 10.0, 10.0)
    zt, b0, b1 = 20.0, 3.4, 1.0                                                          # frame height, base half-width, top half-width
    for sx, sy in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
        h.beam("paint", (sx * b0, sy * b0, SK), (sx * b1, sy * b1, zt), 0.2)
    for z0 in (6.0, 12.0):                                                               # braced panels (ring + X)
        k = (z0 / zt); w0 = b0 + (b1 - b0) * k
        h.prism("paint", rect(w0, w0), z0, z0 + 0.3, top=False)
    for sx, sy, ex, ey in ((1, 1, 1, -1), (1, -1, -1, -1), (-1, -1, -1, 1), (-1, 1, 1, 1)):
        h.beam("paint", (sx * b0, sy * b0, 0.5), (ex * 1.9, ey * 1.9, 12.0), 0.1)
    h.prism("paint", rect(1.9, 1.9), 12.0, 17.0, top=False)                              # stair core
    h.box("metal", -2.0, 2.0, -2.0, 2.0, zt - 1.4, zt - 1.0)                             # gallery
    h.prism("darkglass", ngon(0, 0, 1.2, 8, 0.39), zt - 1.0, zt + 1.6, top=False)       # lantern
    h.prism("metal", ngon(0, 0, 1.35, 8, 0.39), zt + 1.6, zt + 2.0)
    h.pyramid("metal", ngon(0, 0, 1.35, 8, 0.39), zt + 2.0, zt + 3.0)
    h.box("stucco", 4.5, 9.0, -2.5, 2.5, SK, 3.4, top=False)                             # keeper's shed
    gable(h, 4.5, 9.0, -2.5, 2.5, 3.4, 5.0, along="y", wall="stucco", g="roof", over=0.4)

old_point_loma()
new_point_loma()
