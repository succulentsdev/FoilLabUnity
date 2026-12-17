# InterContinental San Diego (BRIC phase two on the old Lane Field, 901 Bayfront Ct; John Portman & Associates, 2018). A 19-storey
# east-west slab on the Broadway edge of the block, dark metal-and-glass curtain wall, on a two-level ballroom podium that fills the
# block to the north and west. The rooftop bar storey is set back from the north (open event terrace).
# OSM: tower part way 935112655 (19 levels; skyline row 4267, 70 m), podium part way 935112654 (2 levels; skyline row 3999).
# Reference frames: sandiegodowntownaerialoldsailingshiptomidwayPOV 73-75 (from the NW: long dark-teal north face with pale vertical
# bands, grey blade at the west end, light strip at the east end), 997-1046 (from the SW along Broadway: dark west end rising above the
# lighter south face, low canopied lobby and a banded podium with a roof lip at the base).
# Detail pass (brief 2): bay piers and slab edges around the two podium levels, a lobby canopy under the 8 m slot, vertical fins on the
# curtain-wall faces, a glass-screened roof terrace with a pergola, a projecting crown slab over the bar storey, fins and a stepped cap on
# the west blade, plant screens and a lift overrun on the roof.
# Frame: heading 90 (x east, y north). Plans below are in the tower-centroid frame (32.716126, -117.171828); the hero anchor sits 4 m
# west and 22 m north of it, the middle of the tower + podium, so the keep-out stays tight.

def _ic_off(ring, d):
    """Mitred outward offset of a ring (returned CCW)."""
    ring = ccw(ring); out = []; n = len(ring)
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        e1 = (p1[0] - p0[0], p1[1] - p0[1]); e2 = (p2[0] - p1[0], p2[1] - p1[1])
        l1, l2 = math.hypot(*e1), math.hypot(*e2)
        n1, n2 = (e1[1] / l1, -e1[0] / l1), (e2[1] / l2, -e2[0] / l2)
        k = d / (1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _ic_band(h, g, ring, d, z0, z1, top=True):
    """A slab edge / coping d metres proud of a ring wall: outer face, top and soffit per edge."""
    ring = ccw(ring); o = _ic_off(ring, d); n = len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]; A, B = o[i], o[(i + 1) % n]
        h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
        if top: h.quad(g, (A[0], A[1], z1), (B[0], B[1], z1), (b[0], b[1], z1), (a[0], a[1], z1))
        h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (B[0], B[1], z0), (A[0], A[1], z0))


# ---- quality pass (brief 3): real floor spandrels, mullion rhythm, varied panes, podium blades, rooftop clutter --------------------------------
def _ic_h(a, b, c, d=0):
    return (a * 73856093 ^ b * 19349663 ^ c * 83492791 ^ d * 2654435761) & 0xffff

def _ic_edge(p0, p1):
    dx, dy = p1[0] - p0[0], p1[1] - p0[1]; l = math.hypot(dx, dy)
    return (dx / l, dy / l), (dy / l, -dx / l), l          # tangent, outward normal (right of travel on a CCW ring), length

def _ic_strip(h, g, p0, p1, z0, z1, proud, top=True):
    """A spandrel / slab-edge strip proud of a wall edge: front face and a top face that catches the light."""
    t, n, l = _ic_edge(p0, p1)
    a = (p0[0] + n[0] * proud, p0[1] + n[1] * proud); b = (p1[0] + n[0] * proud, p1[1] + n[1] * proud)
    h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1))
    if top: h.quad(g, (a[0], a[1], z1), (b[0], b[1], z1), (p1[0], p1[1], z1), (p0[0], p0[1], z1))

def _ic_blade(h, g, p, n, t, hw, d, z0, z1):
    """Vertical blade (mullion / fin): front and both sides, three faces."""
    a = (p[0] - t[0] * hw, p[1] - t[1] * hw); b = (p[0] + t[0] * hw, p[1] + t[1] * hw)
    A = (a[0] + n[0] * d, a[1] + n[1] * d); B = (b[0] + n[0] * d, b[1] + n[1] * d)
    h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
    h.quad(g, (a[0], a[1], z0), (A[0], A[1], z0), (A[0], A[1], z1), (a[0], a[1], z1))
    h.quad(g, (B[0], B[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (B[0], B[1], z1))

def _ic_facade(h, p0, p1, z0, floors, fh, zmull, tag, bay=2.75):
    """One curtain-wall face from p0 to p1 (outward on the right): dark spandrel at every slab edge, a mullion every ~bay m,
    seeded pane variation (darker glass bays, half-drawn blinds) so no two floors read alike."""
    t, n, L = _ic_edge(p0, p1); nb = max(1, int(round(L / bay))); w = L / nb
    P = lambda u, d: (p0[0] + t[0] * u + n[0] * d, p0[1] + t[1] * u + n[1] * d)
    for f in range(floors):
        zf = z0 + f * fh
        _ic_strip(h, "metal", p0, p1, zf, zf + 1.05, 0.16)
        for i in range(nb):
            r = _ic_h(i, f, tag) % 100
            u0, u1 = i * w + 0.12, (i + 1) * w - 0.12; za, zb = zf + 1.1, zf + fh - 0.08
            if r < 20:
                h.quad("darkglass", (*P(u0, 0.05), za), (*P(u1, 0.05), za), (*P(u1, 0.05), zb), (*P(u0, 0.05), zb))
            elif r < 30:
                zc = zb - (zb - za) * (0.35 + 0.25 * ((r - 20) % 3) / 2.0)          # blind drawn part way down
                h.quad("steel", (*P(u0, 0.05), zc), (*P(u1, 0.05), zc), (*P(u1, 0.05), zb), (*P(u0, 0.05), zb))
    for i in range(1, nb):
        _ic_blade(h, "metal", P(i * w, 0.0), n, t, 0.07, 0.22, z0, zmull)

def intercontinental():
    h = Hero("InterContinental San Diego", 32.716324, -117.171871, 90.0, 60.0, 41.0)
    T = lambda ring: [(x + 4.0, y - 22.0) for x, y in ring]
    def tb(g, x0, x1, y0, y1, z0, z1, top=True):      # box in the plan frame
        h.box(g, x0 + 4.0, x1 + 4.0, y0 - 22.0, y1 - 22.0, z0, z1, top)
    zp, zt, zr = 10.5, 62.0, 66.0                     # podium roof, terrace level, rooftop-bar roof
    podium = T([(-49, -12), (-39, -12), (-39, -7), (48, -7), (48, 52), (-29, 56), (-44, 52), (-46, 9), (-57, 7), (-57, 2)])
    h.prism("darkglass", podium, SK, 5.0, top=False)  # street-level shops and lobby glazing
    h.prism("metal", podium, 5.0, zp, top_g="roof")   # ballroom level, dark metal panels
    # podium: a slab edge between the two levels, a coping lip, and bay piers up both levels on the faces that look at the water and Broadway
    _ic_band(h, "concrete", podium, 0.4, 4.7, 5.5)
    _ic_band(h, "concrete", podium, 0.3, zp - 0.2, zp + 1.1, top=False)
    h.cap("roof", _ic_off(podium, 0.3), zp + 1.1, True)
    pn = len(podium)
    for i in range(pn):
        a, b = podium[i], podium[(i + 1) % pn]; Ls = math.hypot(b[0] - a[0], b[1] - a[1])
        if Ls < 12.0: continue
        m = max(1, int(round(Ls / 10.0))); nx, ny = (b[1] - a[1]) / Ls, (a[0] - b[0]) / Ls
        if nx > 0.9: continue          # the east face is hidden behind the neighbouring block
        for k in range(1, m):
            t = k / m; px, py = a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t
            c = (px + nx * 0.25, py + ny * 0.25)
            h.obox("concrete", c[0], c[1], math.atan2(b[1] - a[1], b[0] - a[0]), 0.4, 0.3, SK, zp - 0.2, top=False)
    # lobby canopy over the entrance under the 8 m slot (the slot in the south face marks the entry): a thin flat slab on four slim columns
    cx0, cx1 = -22.0, 6.0
    tb("concrete", cx0, cx1, -17.5, -7.0, 6.0, 6.7)
    tb("metal", cx0, cx1, -17.7, -17.5, 6.0, 7.1)
    for x in (cx0 + 2.0, -8.0 - 1.0, cx1 - 2.0):
        tb("metal", x - 0.3, x + 0.3, -17.0, -16.4, SK, 6.0, top=False)
    # the slab: west fin, an 8 m slot in the south face, the notched south-east corner
    tower = T([(-33, 14), (-33, 5), (-39, 5), (-39, -7), (-12, -7), (-12, -2), (-4, -2), (-4, -7), (40, -7), (40, -3), (48, -3), (48, 14)])
    h.prism("glass", tower, zp, zt, top_g="roof")
    top = T([(-39, -7), (-12, -7), (-12, -2), (-4, -2), (-4, -7), (40, -7), (40, -3), (48, -3), (48, 6), (-33, 6), (-33, 5), (-39, 5)])
    h.prism("glass", top, zt, zr)
    # vertical fins on the long faces (the pale bands in the NW frames), one per ~11 m, full height of the curtain wall
    for xa, xb in ((-39.0, -12.0), (-4.0, 40.0)):
        n = max(1, int(round((xb - xa) / 11.0)))
        for k in range(n + 1):
            x = xa + (xb - xa) * k / n
            tb("concrete", x - 0.3, x + 0.3, -7.55, -7.0, zp, zr, top=False)      # south face
    n = 8
    for k in range(n + 1):
        x = -33.0 + 81.0 * k / n
        tb("concrete", x - 0.3, x + 0.3, 14.0, 14.5, zp, zt, top=False)           # north face below the terrace
        if k > 0 and k < n: tb("concrete", x - 0.3, x + 0.3, 6.0, 6.5, zt, zr, top=False)   # set-back storey of the bar
    # crown: a projecting slab over the bar storey with a deep metal fascia, then the plant behind a low screen
    _ic_band(h, "metal", top, 1.0, zr, zr + 1.2, top=False)
    h.cap("roof", _ic_off(top, 1.0), zr + 1.2, True)
    # the open terrace along the north edge: low curb, glass screen, metal cap rail; an overhead pergola of slim posts and a lattice slab
    x0, x1 = T([(-33, 14)])[0][0], T([(48, 14)])[0][0]
    tb("concrete", -33.4, 48.4, 13.5, 14.2, zt, zt + 0.55)
    tb("darkglass", -33.2, 48.2, 14.0, 14.1, zt + 0.55, zt + 1.7, top=False)
    tb("metal", -33.4, 48.4, 13.9, 14.3, zt + 1.7, zt + 1.85)
    for xe in (-33.2, 48.2):                                                      # screen returns on the two ends
        tb("darkglass", xe - 0.05, xe + 0.05, 6.4, 14.0, zt + 0.55, zt + 1.7, top=False)
    for x in (-20.0, -4.0, 12.0, 28.0, 42.0):
        for y in (8.5, 12.0):
            tb("metal", x - 0.2, x + 0.2, y - 0.2, y + 0.2, zt, zt + 3.2, top=False)
    tb("metal", -22.0, 44.0, 8.0, 12.5, zt + 3.2, zt + 3.5)
    # the dark metal blade at the west end rises above the roof, finned on its west face with a stepped cap; a light service strip on the east end
    (bx0, by0), (bx1, by1) = T([(-39.4, -7.4), (-32.8, 5.4)])
    h.box("metal", bx0, bx1, by0, by1, zp, 70.0)                              # (reads dark in both the NW and SW frames)
    for yy in (-5.0, -0.5, 4.0):
        tb("metal", -41.2, -39.4, yy - 0.35, yy + 0.35, zp + 4.0, 70.0, top=False)
    tb("metal", -40.2, -32.0, -8.0, 5.9, 70.0, 70.8)                          # cap overhang
    tb("metal", -38.2, -34.0, -4.0, 2.0, 70.8, 72.6)                          # stepped top
    (ex0, ey0), (ex1, ey1) = T([(47.6, 2.0), (48.5, 12.0)])
    h.box("concrete", ex0, ex1, ey0, ey1, zp, zt + 1.4)
    for yy in (5.5, 9.0):
        h.quad("darkglass", (ex1 + 0.04, yy - 22.0 - 0.4, zp + 6.0), (ex1 + 0.04, yy - 22.0 + 0.4, zp + 6.0), (ex1 + 0.04, yy - 22.0 + 0.4, zt), (ex1 + 0.04, yy - 22.0 - 0.4, zt))
    # ---- quality pass -------------------------------------------------------------------------------------------------------------
    FH = (zt - zp) / 16.0
    for k, (p0, p1) in enumerate((((-39, -7), (-12, -7)), ((-4, -7), (40, -7)), ((40, -3), (48, -3)), ((48, 14), (-33, 14)))):
        a, b = T([p0, p1]); _ic_facade(h, a, b, zp, 16, FH, zt if k == 3 else zr, k + 1)
    # the slot sides and back (the lobby entry recess in the south face): spandrels only
    for k, (p0, p1) in enumerate((((-12, -2), (-4, -2)),)):
        a, b = T([p0, p1]); [_ic_strip(h, "metal", a, b, zp + f * FH, zp + f * FH + 1.05, 0.12) for f in range(16)]
    # west blade: floor joints and a few dark vent slits on the face the SW water sees
    for f in range(1, 16):
        zj = zp + f * FH
        a, b = T([(-39.4, 5.4), (-39.4, -7.4)]); _ic_strip(h, "steel", a, b, zj, zj + 0.25, 0.1, top=False)
    # podium: ballroom-level blades every ~3.5 m and a storefront transom + mullions at street level, on every edge that is not the hidden east face
    for i in range(pn):
        a, b = podium[i], podium[(i + 1) % pn]; t_, n_, Ls = _ic_edge(a, b)
        if n_[0] > 0.9 or Ls < 4.0: continue
        _ic_strip(h, "metal", a, b, 3.5, 3.75, 0.1)                                   # storefront transom
        nb = max(1, int(round(Ls / 3.5)))
        for k in range(1, nb):
            u = Ls * k / nb; pc = (a[0] + t_[0] * u, a[1] + t_[1] * u)
            _ic_blade(h, "metal", pc, n_, t_, 0.11, 0.2, 5.1, zp - 0.2)
            if k % 2 == 0: _ic_blade(h, "metal", pc, n_, t_, 0.06, 0.12, SK + 4.0, 3.5)
    # rooftop: louvre slats on the plant screen, a window-washing rig on the crown, two masts
    (mx0, my0), (mx1, my1) = T([(6, -4), (22, 3)])
    for j in range(5):
        z = zr + 1.5 + j * 0.4
        h.box("steel", mx0 - 1.0, mx1 + 1.0, my0 - 1.12, my0 - 1.0, z, z + 0.14, top=True)
    for x in (-30.0, 36.0):
        bx0, bx1 = T([(x, 0)])[0][0] - 1.3, T([(x, 0)])[0][0] + 1.3
        h.box("metal", bx0, bx1, -22.0 + 2.0, -22.0 + 3.6, zr + 1.2, zr + 2.6)
        h.beam("metal", (bx0 + 1.3, -22.0 + 2.8, zr + 2.6), (bx0 + 1.3, -22.0 - 3.5, zr + 3.4), 0.18)
    h.beam("metal", (T([(-4.0, 0)])[0][0], -22.0 + 0.5, zr + 1.2), (T([(-4.0, 0)])[0][0], -22.0 + 0.5, zr + 12.0), 0.1)
    h.beam("metal", (-37.0 + 4.0 - 1.0, -22.0 - 1.0, 72.6), (-37.0 + 3.0, -22.0 - 1.0, 82.0), 0.09)
    # roof plant: a screened plant block and a lift overrun above the bar storey
    (mx0, my0), (mx1, my1) = T([(6, -4), (22, 3)])
    h.box("metal", mx0, mx1, my0, my1, zr + 1.2, zr + 3.2)                    # rooftop plant
    h.box("metal", mx0 - 1.0, mx1 + 1.0, my0 - 1.0, my1 + 1.0, zr + 1.2, zr + 1.9, top=False)   # screen skirt
    tb("concrete", 30.0, 36.0, -4.0, 2.0, zr + 1.2, zr + 4.4)
    tb("metal", -24.0, -16.0, -3.0, 2.0, zr + 1.2, zr + 2.8)

intercontinental()
