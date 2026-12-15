# blender_cda_resort.py: the Coeur d'Alene Resort Lake Tower as a hero mesh, built procedurally in Blender.
# Run: blender -b --factory-startup -P blender_cda_resort.py -- <out.bytes> [preview_dir]
# Facts (OSM way 1068866013, sah-archipedia, Wikipedia, photos): 18 storeys, 65.8 m, footprint ~50 m E-W x 20 m N-S. R.G. Nelson's
# cluster of slender stepped bays in cream stucco, rising to the centre, each capped by a steep terracotta gable facing the lake
# (south) and the town, with cross gables and dormers on the exposed slopes, slim chimney stacks, white-railed balconies stacked in
# columns on every bay face, a dark glass restaurant band low on the lake face and a columned, glazed lobby at the base.
# Local frame: x east along the long axis, y north, z up, metres, origin at the footprint centre on the ground (x +-25, y +-10).
# Output "FLHM" v1 (little-endian): u8 groups; per group: u16 name len, name, u32 nv, nv x (3 f32 pos, 3 f32 normal), u32 ni, ni x u32.
# Groups: facade (window wall behind the balconies, the shader's facade projection), stone (cream stucco: piers, spandrels, cornices,
# gable ends, chimneys), trim (white balcony rails, bargeboards), roof (terracotta), dark (lobby / restaurant glass, soffits, gable glass).
import bpy, struct, sys, math, os
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "cda-resort.bytes"
PREVIEW = argv[1] if len(argv) > 1 else None

GF = 5.0           # double-height lobby
FL = 3.05          # storey
PITCH = math.radians(55)
OVER = 0.6         # roof overhang
INSET = 0.4        # window wall behind the stucco face
BAL = 1.4          # balcony depth past the face
RAIL = 1.05

# bays west -> east: x0, x1, half depth, storeys. Overlapping by 0.5 m so no faces are coplanar.
BAYS = [(-25.0, -18.0, 5.0, 11), (-18.5, -11.0, 7.5, 14), (-11.5, -4.5, 9.0, 16), (-5.0, 5.0, 10.0, 18),
        (4.5, 11.5, 8.5, 16), (11.0, 18.5, 7.0, 14), (18.0, 25.0, 5.5, 12)]
RESTAURANT = {2, 3, 4}   # bays with the dark glass band across the lake face (storey 4)

groups = {k: ([], []) for k in ("facade", "stone", "trim", "roof", "dark")}

def poly(g, pts, away=None):
    """Flat polygon, fan-triangulated; the normal from the winding (Newell), turned to face away from `away` when given."""
    p = [Vector(x) for x in pts]
    n = Vector((0, 0, 0))
    for i in range(len(p)):
        a, b = p[i], p[(i + 1) % len(p)]
        n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
    if n.length < 1e-9: return
    n.normalize()
    if away is not None:
        c = sum(p, Vector()) / len(p)
        if n.dot(c - Vector(away)) < 0: p.reverse(); n = -n
    V, I = groups[g]; base = len(V)
    for q in p: V.append((q.x, q.y, q.z, n.x, n.y, n.z))
    for i in range(1, len(p) - 1): I += [base, base + i, base + i + 1]

def box(g, x0, x1, y0, y1, z0, z1, top=True, bottom=False, faces="nsew"):
    c = ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
    if "s" in faces: poly(g, [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], c)
    if "n" in faces: poly(g, [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], c)
    if "w" in faces: poly(g, [(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)], c)
    if "e" in faces: poly(g, [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], c)
    if top: poly(g, [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], c)
    if bottom: poly(g, [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], c)

def eave_of(n): return GF + (n - 1) * FL

# ---- face helpers: a face is a vertical plane; (u, v) = along the face, outward ------------------------------------------------------
class Face:
    """A bay face. o: the outer line's start point (x, y); t: unit along the face; out: unit outward; w: width."""
    def __init__(self, o, t, out, w): self.o, self.t, self.out, self.w = Vector((*o, 0)), Vector((*t, 0)), Vector((*out, 0)), w
    def P(self, u, d, z): return self.o + self.t * u + self.out * d + Vector((0, 0, z))
    def box(self, g, u0, u1, d0, d1, z0, z1, top=True, bottom=False):
        """An oriented box in face space (d: outward distance from the outer line)."""
        cs = [self.P(u, d, z) for u in (u0, u1) for d in (d0, d1) for z in (z0, z1)]
        c = sum(cs, Vector()) / 8
        def q(a, b, cc, dd): poly(g, [tuple(a), tuple(b), tuple(cc), tuple(dd)], tuple(c))
        P = self.P
        q(P(u0, d1, z0), P(u1, d1, z0), P(u1, d1, z1), P(u0, d1, z1))   # front
        q(P(u0, d0, z0), P(u1, d0, z0), P(u1, d0, z1), P(u0, d0, z1))   # back
        q(P(u0, d0, z0), P(u0, d1, z0), P(u0, d1, z1), P(u0, d0, z1))
        q(P(u1, d0, z0), P(u1, d1, z0), P(u1, d1, z1), P(u1, d0, z1))
        if top: q(P(u0, d0, z1), P(u1, d0, z1), P(u1, d1, z1), P(u0, d1, z1))
        if bottom: q(P(u0, d0, z0), P(u1, d0, z0), P(u1, d1, z0), P(u0, d1, z0))

def columns(w):
    """Balcony columns along a face of width w: (u0, u1) spans, stucco piers between and at the corners."""
    if w < 9.0: return [(w / 2 - 1.7, w / 2 + 1.7)]
    if w < 12.0: return [(1.0, 4.4), (w - 4.4, w - 1.0)]
    k = 3; pier = 0.9; cw = (w - 2 * 1.0 - (k - 1) * pier) / k
    return [(1.0 + i * (cw + pier), 1.0 + i * (cw + pier) + cw) for i in range(k)]

def balcony(f, u0, u1, z):
    """Slab, white rail on three sides, a darker soffit line."""
    f.box("stone", u0, u1, -INSET, BAL, z - 0.22, z, top=True, bottom=True)
    f.box("trim", u0, u1, BAL - 0.07, BAL, z, z + RAIL)                     # front rail panel
    f.box("trim", u0, u0 + 0.07, 0, BAL - 0.07, z, z + RAIL)                # side rails
    f.box("trim", u1 - 0.07, u1, 0, BAL - 0.07, z, z + RAIL)
    f.box("trim", u0, u1, BAL - 0.09, BAL + 0.02, z + RAIL, z + RAIL + 0.07)   # handrail cap

def dressed_face(f, z_from, z_to, storeys_from, n, balconies=True, restaurant=False):
    """Stucco face from z_from to z_to: piers / spandrels at the outer line, the window wall INSET behind in each balcony column,
    a balcony per storey (none on the restaurant storey, which is a dark glass band)."""
    cols = columns(f.w) if balconies else []
    edges = [0.0] + [u for c in cols for u in c] + [f.w]
    for i in range(0, len(edges), 2):   # between columns: stucco piers, or a punched-window panel (facade) flanked by piers where wide
        a, b = edges[i], edges[i + 1]
        if b - a > 2.4:
            f.box("stone", a, a + 0.7, -INSET, 0, z_from, z_to, top=True); f.box("stone", b - 0.7, b, -INSET, 0, z_from, z_to, top=True)
            f.box("facade", a + 0.7, b - 0.7, -INSET, -0.12, z_from, z_to, top=False)
        elif b - a > 0.05: f.box("stone", a, b, -INSET, 0, z_from, z_to, top=True)
    for (u0, u1) in cols:
        for s in range(storeys_from, n):
            z = GF + (s - 1) * FL
            if z < z_from + 0.5 or z > z_to - 1.0: continue
            if restaurant and s == 4: continue
            balcony(f, u0, u1, z)
    if not balconies:
        f.box("stone", 0, 0.9, -INSET, 0, z_from, z_to); f.box("stone", f.w - 0.9, f.w, -INSET, 0, z_from, z_to)
        for s in range(storeys_from, n + 1, 2):   # floor bands
            z = GF + (s - 1) * FL
            if z_from < z < z_to: f.box("stone", 0.9, f.w - 0.9, -INSET, 0.05, z - 0.25, z + 0.1)

def faces_of(x0, x1, hw):
    return {"s": Face((x0, -hw), (1, 0), (0, -1), x1 - x0), "n": Face((x1, hw), (-1, 0), (0, 1), x1 - x0),
            "w": Face((x0, hw), (0, -1), (-1, 0), 2 * hw), "e": Face((x1, -hw), (0, 1), (1, 0), 2 * hw)}

def gable_roof(x0, x1, y0, y1, ze, along_y=True, gables=(True, True), dormers=(), chimney=None):
    """Steep terracotta gable over [x0,x1] x [y0,y1] from ze: ridge along y (gables N / S) or along x (gables E / W).
    Bargeboards in white, a dark triangular gable window, a ridge cap. Returns the ridge height."""
    if along_y:
        half = (x1 - x0) / 2; xm = (x0 + x1) / 2; rise = (half + OVER) * math.tan(PITCH); zr = ze + rise
        ya, yb = y0 - OVER, y1 + OVER; inside = (xm, (y0 + y1) / 2, ze)
        poly("roof", [(x0 - OVER, ya, ze), (xm, ya, zr), (xm, yb, zr), (x0 - OVER, yb, ze)], inside)
        poly("roof", [(x1 + OVER, ya, ze), (xm, ya, zr), (xm, yb, zr), (x1 + OVER, yb, ze)], inside)
        poly("dark", [(x0 - OVER, ya, ze - 0.02), (x1 + OVER, ya, ze - 0.02), (x1 + OVER, yb, ze - 0.02), (x0 - OVER, yb, ze - 0.02)], (xm, 0, ze + 5))
        box("roof", xm - 0.22, xm + 0.22, ya - 0.05, yb + 0.05, zr - 0.15, zr + 0.25)
        for side, y, on in ((-1, y0, gables[0]), (1, y1, gables[1])):
            if not on: continue
            gr = half * math.tan(PITCH)
            poly("stone", [(x0, y, ze), (x1, y, ze), (xm, y, ze + gr)], (xm, y - side, ze))
            # white bargeboards just under the roof edge
            yy = y + side * (OVER - 0.05)
            for sx in (-1, 1):
                xe = xm + sx * (half + OVER)
                a, b = Vector((xe, yy, ze)), Vector((xm, yy, zr))
                d = (b - a).normalized(); nrm = Vector((0, 0, -1)) - d * d.z; nrm.normalize()
                poly("trim", [tuple(a), tuple(b), tuple(b + nrm * 0.45), tuple(a + nrm * 0.45)], (xm, y - side, ze))
            # gable glass: a tall dark triangle with a white mullion frame
            wh = half * 0.42; wz = ze + 0.8
            yw = y + side * 0.06
            poly("trim", [(xm - wh - 0.18, yw, wz - 0.18), (xm + wh + 0.18, yw, wz - 0.18), (xm, yw, wz + (wh + 0.18) * math.tan(PITCH) * 1.05)], (xm, y - side, wz))
            yw2 = y + side * 0.1
            poly("dark", [(xm - wh, yw2, wz), (xm + wh, yw2, wz), (xm, yw2, wz + wh * math.tan(PITCH))], (xm, y - side, wz))
            box("trim", xm - 0.06, xm + 0.06, min(yw2, yw2 + side * 0.08), max(yw2, yw2 + side * 0.08), wz, wz + wh * math.tan(PITCH) - 0.2)
        for (side, yc) in dormers: dormer_x(x0, x1, ze, zr, side, yc)
        if chimney is not None:
            cx, cy, hgt = chimney
            chim(cx, cy, ze, zr + hgt)
        return zr
    else:
        half = (y1 - y0) / 2; ym = (y0 + y1) / 2; rise = (half + OVER) * math.tan(PITCH); zr = ze + rise
        xa, xb = x0 - OVER, x1 + OVER; inside = ((x0 + x1) / 2, ym, ze)
        poly("roof", [(xa, y0 - OVER, ze), (xa, ym, zr), (xb, ym, zr), (xb, y0 - OVER, ze)], inside)
        poly("roof", [(xa, y1 + OVER, ze), (xa, ym, zr), (xb, ym, zr), (xb, y1 + OVER, ze)], inside)
        box("roof", xa - 0.05, xb + 0.05, ym - 0.22, ym + 0.22, zr - 0.15, zr + 0.25)
        for side, x in ((-1, x0), (1, x1)):
            gr = half * math.tan(PITCH)
            poly("stone", [(x, y0, ze), (x, y1, ze), (x, ym, ze + gr)], (x - side, ym, ze))
            wh = half * 0.4; wz = ze + 0.7; xw = x + side * 0.08
            poly("dark", [(xw, ym - wh, wz), (xw, ym + wh, wz), (xw, ym, wz + wh * math.tan(PITCH))], (x - side, ym, wz))
        return zr

def dormer_x(x0, x1, ze, zr, side, yc, hw=1.0):
    """A dormer on the west (side -1) or east (+1) slope of a ridge-along-y roof, facing out, centred at y = yc."""
    xs = x0 - OVER if side < 0 else x1 + OVER        # the eave line
    t = math.tan(PITCH)
    def zs(x): return ze + abs(x - xs) * t            # slope height at x
    xf = (x0 + 1.0) if side < 0 else (x1 - 1.0)      # dormer front, a metre inside the wall line
    zb = zs(xf) - 0.25; zt = zb + 2.3; rd = (hw + 0.2) * math.tan(math.radians(50))
    def back(z): return xs - side * (z - ze) / t      # x where the slope reaches z
    xbe, xbr = back(zt), back(zt + rd)
    inside = (xf - side * 2, yc, zb)
    poly("stone", [(xf, yc - hw, zb), (xf, yc + hw, zb), (xf, yc + hw, zt), (xf, yc - hw, zt)], inside)
    poly("stone", [(xf, yc - hw, zt), (xf, yc + hw, zt), (xf, yc, zt + rd * hw / (hw + 0.2))], inside)
    for sy in (-1, 1):
        poly("stone", [(xf, yc + sy * hw, zb), (xf, yc + sy * hw, zt), (xbe, yc + sy * hw, zt)], (xf, yc, zt))
    xo = xf + side * 0.3
    poly("roof", [(xo, yc - hw - 0.2, zt), (xbe, yc - hw - 0.2, zt), (xbr, yc, zt + rd), (xo, yc, zt + rd)], (xf, yc + 5, zt))
    poly("roof", [(xo, yc + hw + 0.2, zt), (xbe, yc + hw + 0.2, zt), (xbr, yc, zt + rd), (xo, yc, zt + rd)], (xf, yc - 5, zt))
    xw = xf + side * 0.04
    poly("trim", [(xw, yc - 0.75, zb + 0.35), (xw, yc + 0.75, zb + 0.35), (xw, yc + 0.75, zt - 0.2), (xw, yc - 0.75, zt - 0.2)], inside)
    xw = xf + side * 0.07
    poly("dark", [(xw, yc - 0.6, zb + 0.45), (xw, yc + 0.6, zb + 0.45), (xw, yc + 0.6, zt - 0.32), (xw, yc - 0.6, zt - 0.32)], inside)

def chim(cx, cy, z0, z1, s=0.7):
    box("stone", cx - s, cx + s, cy - s, cy + s, z0, z1)
    box("stone", cx - s - 0.15, cx + s + 0.15, cy - s - 0.15, cy + s + 0.15, z1 - 0.9, z1 - 0.6)   # band
    box("roof", cx - s - 0.2, cx + s + 0.2, cy - s - 0.2, cy + s + 0.2, z1, z1 + 0.3)             # terracotta cap
    box("dark", cx - 0.25, cx + 0.25, cy - 0.25, cy + 0.25, z1 + 0.3, z1 + 0.7)                 # flue

# ---- the tower ------------------------------------------------------------------------------------------------------------------------
eaves = [eave_of(n) for (_, _, _, n) in BAYS]
for i, (x0, x1, hw, n) in enumerate(BAYS):
    eave = eaves[i]
    F = faces_of(x0, x1, hw)
    # lobby: dark glass behind stucco columns and a beam, on the faces that reach the ground
    box("dark", x0 + 1.0, x1 - 1.0, -hw + 1.0, hw - 1.0, -2.0, GF, top=False)
    for key in "sn":
        f = F[key]; k = max(2, int(f.w / 3.4) + 1)
        for j in range(k):
            u = 0.45 + (f.w - 0.9) * j / (k - 1)
            f.box("stone", u - 0.45, u + 0.45, -0.9, 0.0, -2.0, GF)
        f.box("stone", 0, f.w, -1.0, 0.1, GF - 0.8, GF + 0.2)
    for key in "we":
        f = F[key]
        f.box("stone", 0, 0.9, -0.9, 0, -2.0, GF); f.box("stone", f.w - 0.9, f.w, -0.9, 0, -2.0, GF)
        f.box("stone", 0, f.w, -1.0, 0.1, GF - 0.8, GF + 0.2)
    # the tower body: the window-wall core INSET behind, dressed faces in front
    box("facade", x0 + INSET, x1 - INSET, -hw + INSET, hw - INSET, GF, eave, top=False)
    rest = i in RESTAURANT
    dressed_face(F["s"], GF, eave, 2, n, True, rest)
    dressed_face(F["n"], GF, eave, 2, n, True, False)
    for key, nb in (("w", i - 1), ("e", i + 1)):
        exposed_from = GF if nb < 0 or nb >= len(BAYS) else eaves[nb] + 1.0 + (BAYS[nb][1] - BAYS[nb][0]) / 2 * math.tan(PITCH) * 0.5
        if exposed_from >= eave: continue
        end = nb < 0 or nb >= len(BAYS)
        dressed_face(F[key], exposed_from, eave, 2, n, balconies=end)
    if rest:   # the restaurant: a dark glass band on storey 4 across the lake face, stucco slabs above and below
        f = F["s"]; z = GF + 3 * FL
        f.box("dark", 0.3, f.w - 0.3, -INSET, 0.9, z, z + FL, top=False)
        f.box("stone", -0.1, f.w + 0.1, -INSET, 1.2, z - 0.35, z, bottom=True)
        f.box("stone", -0.1, f.w + 0.1, -INSET, 1.2, z + FL, z + FL + 0.45, bottom=True)
    # cornice
    box("stone", x0 - 0.35, x1 + 0.35, -hw - 0.35, hw + 0.35, eave, eave + 0.75, bottom=True)
    ze = eave + 0.75
    # dormers on the slopes that stand clear of the neighbours
    dorm = []
    for side, nb in ((-1, i - 1), (1, i + 1)):
        nbe = eaves[nb] if 0 <= nb < len(BAYS) else -99
        if eave - nbe > 4.0:
            for yc in ((-hw * 0.45, hw * 0.45) if hw > 8 else (0.0,)): dorm.append((side, yc))
    chimney = None
    if i in (1, 5): chimney = ((x0 + x1) / 2, hw - 2.2, 3.5)
    zr = gable_roof(x0, x1, -hw, hw, ze, True, (True, True), dorm, chimney)
    if i == 3:   # the core's cross gable: gables east and west over the neighbours' roofs
        gable_roof(x0, x1, -3.6, 3.6, ze, False)
        # copper-capped finial spires on the main gables
        for y in (-hw - OVER + 0.3, hw + OVER - 0.3):
            box("trim", -0.12, 0.12, y - 0.12, y + 0.12, zr, zr + 2.2)

# the tall chimney stack on the west flank of the core, rising past the west bays' roofs
chim(-5.8, -9.75, 0.0, eaves[3] + 4.0, 0.75)
chim(6.2, -7.6, eaves[4] - 2.0, eaves[4] + 7.0, 0.6)

# ---- write -------------------------------------------------------------------------------------------------------------------------------
with open(OUT, "wb") as f:
    f.write(b"FLHM"); f.write(struct.pack("<IB", 1, len(groups)))
    for name, (V, I) in groups.items():
        nb = name.encode(); f.write(struct.pack("<H", len(nb)) + nb)
        f.write(struct.pack("<I", len(V)))
        for v in V: f.write(struct.pack("<6f", *v))
        f.write(struct.pack("<I", len(I))); f.write(struct.pack("<%dI" % len(I), *I))
print("FLHM", OUT, {k: (len(v[0]), len(v[1]) // 3) for k, v in groups.items()}, "tris", sum(len(v[1]) // 3 for v in groups.values()))

# ---- preview renders from the reference photo angles ------------------------------------------------------------------------------------
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    cols = {"stone": (0.70, 0.63, 0.50, 1), "trim": (0.85, 0.84, 0.80, 1), "roof": (0.55, 0.16, 0.07, 1), "dark": (0.02, 0.025, 0.03, 1)}
    for name, (V, I) in groups.items():
        me = bpy.data.meshes.new(name)
        me.from_pydata([v[:3] for v in V], [], [tuple(I[i:i + 3]) for i in range(0, len(I), 3)])
        me.validate(); ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob)
        mat = bpy.data.materials.new(name); mat.use_nodes = True; nt = mat.node_tree
        bsdf = nt.nodes["Principled BSDF"]
        if name == "facade":   # punched windows: a brick pattern in (along-wall, z) with cream mortar = the in-game facade read
            tc = nt.nodes.new("ShaderNodeTexCoord"); sp = nt.nodes.new("ShaderNodeSeparateXYZ"); add = nt.nodes.new("ShaderNodeMath")
            cb = nt.nodes.new("ShaderNodeCombineXYZ"); br = nt.nodes.new("ShaderNodeTexBrick")
            nt.links.new(tc.outputs["Object"], sp.inputs[0]); nt.links.new(sp.outputs[0], add.inputs[0]); nt.links.new(sp.outputs[1], add.inputs[1])
            nt.links.new(add.outputs[0], cb.inputs[0]); nt.links.new(sp.outputs[2], cb.inputs[1]); nt.links.new(cb.outputs[0], br.inputs["Vector"])
            br.offset = 0.0; br.inputs["Scale"].default_value = 1.0; br.inputs["Brick Width"].default_value = 1.7; br.inputs["Row Height"].default_value = FL
            br.inputs["Mortar Size"].default_value = 0.45; br.inputs["Color1"].default_value = (0.05, 0.07, 0.09, 1); br.inputs["Color2"].default_value = (0.06, 0.08, 0.1, 1)
            br.inputs["Mortar"].default_value = cols["stone"]
            nt.links.new(br.outputs["Color"], bsdf.inputs["Base Color"])
        else:
            bsdf.inputs["Base Color"].default_value = cols[name]
        bsdf.inputs["Roughness"].default_value = 0.15 if name == "dark" else 0.75
        me.materials.append(mat)
    # water and a far shore
    bpy.ops.mesh.primitive_plane_add(size=3000, location=(0, 0, -0.5)); water = bpy.context.object
    wm = bpy.data.materials.new("water"); wm.use_nodes = True; wb = wm.node_tree.nodes["Principled BSDF"]
    wb.inputs["Base Color"].default_value = (0.02, 0.07, 0.12, 1); wb.inputs["Roughness"].default_value = 0.08; water.data.materials.append(wm)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sun.data.energy = 5.5; sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))   # afternoon sun from the southwest
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.42, 0.58, 0.85, 1); bg.inputs[1].default_value = 0.45
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "CYCLES"
    sc.render.resolution_x, sc.render.resolution_y = 1000, 700
    sc.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in sc.view_settings.bl_rna.properties["view_transform"].enum_items] else "Standard"
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    # (name, camera position, aim point, lens): the lake face from the southwest across the water (photo 2), the east flank over the
    # marina (photo 3), the aerial from the town side (photo 1)
    views = [("lake_sw", (-95, -175, 6), (0, 0, 34), 42), ("marina_se", (70, -60, 22), (-4, 0, 38), 26), ("aerial_ne", (95, 120, 120), (0, 0, 30), 40),
             ("roofs_s", (0, -70, 75), (0, 0, 55), 40)]
    for name, pos, aim, lens in views:
        cam.location = pos; d = Vector(aim) - Vector(pos); cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler(); cam.data.lens = lens
        cam.data.clip_end = 5000
        sc.render.filepath = os.path.join(PREVIEW, name + ".png")
        bpy.ops.render.render(write_still=True)
