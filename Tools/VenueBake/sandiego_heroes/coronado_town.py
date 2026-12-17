# coronado_town.py: the Hotel del Coronado (1888), the one big iconic Coronado structure that stands up over the town behind the bay shore as seen from the
# Embarcadero spawn (32.709, -117.182): it is ~3.1 km almost due south, its red conical Crown Room roof (~38 m) and 17 m red roofs clear the 8 m houses in front.
# exec'd into blender_sandiego_heroes.py; defines and calls coronado_hotel_del() (one new hero). Local frame heading 150 (the beach / Ocean Blvd runs
# NNW-SSE): x along the shore, y to the left = inland (toward the bay side we see). Origin = the hotel centre. Not OSM-exact: a four-wing ring of 7-storey
# white Victorian wings (200 x 90 m outer, 18 m wings round a courtyard), red hip roofs, a big conical Crown Room rotunda on the inland wing, four corner
# turrets and a dark window band on every outer face. Keep-out box covers the whole ring so the flat OSM extrusions do not double up. ~450 tris.
def coronado_hotel_del():
    h = Hero("Hotel del Coronado", 32.6810, -117.1783, 150.0, 108.0, 52.0)
    OX, OY, IX, IY, W = 95.0, 42.0, 77.0, 24.0, 15.0     # outer / inner half extents; wall height
    ring_o = [(-OX, -OY), (OX, -OY), (OX, OY), (-OX, OY)]
    # four wings (boxes meeting at the corners), each with a hip roof
    wings = [(-OX, OX, -OY, -IY), (-OX, OX, IY, OY), (-OX, -IX, -IY, IY), (IX, OX, -IY, IY)]
    for x0, x1, y0, y1 in wings:
        h.box("paint", x0, x1, y0, y1, SK, W, top=False)
        hip(h, x0, x1, y0, y1, W - 0.2, W + 5.5, over=0.8)
        # dark window bands on the two outer long faces only (far-field read)
    for yy, face in ((OY + 0.06, 1), (-OY - 0.06, -1)):
        for z0, z1 in ((3.0, 5.2), (7.0, 9.2), (11.0, 13.2)):
            q = [(-OX + 3, yy, z0), (OX - 3, yy, z0), (OX - 3, yy, z1), (-OX + 3, yy, z1)]
            h.poly("window", q if face > 0 else q[::-1])
    for xx, face in ((OX + 0.06, 1), (-OX - 0.06, -1)):
        for z0, z1 in ((3.0, 5.2), (7.0, 9.2), (11.0, 13.2)):
            q = [(xx, -OY + 3, z0), (xx, OY - 3, z0), (xx, OY - 3, z1), (xx, -OY + 3, z1)]
            h.poly("window", q if face > 0 else q[::-1])
    # Crown Room rotunda: tall drum with a big red cone and a spire, set on the inland wing
    c = (-8.0, IY + 6.0)
    drum = ngon(c[0], c[1], 15.0, 12)
    h.prism("paint", drum, W, 24.0, top=False)
    h.pyramid("terracotta", ngon(c[0], c[1], 16.0, 12), 24.0, 40.0, c)
    h.beam("metal", (c[0], c[1], 40.0), (c[0], c[1], 45.0), 0.25)
    # four corner turrets with small red cones, and two mid-wing gables
    for sx in (-1, 1):
        for sy in (-1, 1):
            p = (sx * (OX - 5.0), sy * (OY - 5.0))
            h.prism("paint", ngon(p[0], p[1], 5.0, 8), W, 24.0, top=False)
            h.pyramid("terracotta", ngon(p[0], p[1], 5.8, 8), 24.0, 33.0, p)
    # lift/stair stacks and chimneys on the roofs
    for x in (-50.0, 30.0, 62.0):
        h.obox("terracotta", x, 32.0, 0.0, 1.6, 1.6, W + 3.0, W + 9.0)
        h.obox("terracotta", x - 20.0, -32.0, 0.0, 1.6, 1.6, W + 3.0, W + 8.0)

coronado_hotel_del()
