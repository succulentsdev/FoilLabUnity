# blender_cda_marina.py: the Coeur d'Alene Resort marina kit, built procedurally in Blender: the blue peaked canvas slip cover (the
# marina's signature, a sawtooth of gables down every slip row), the terracotta-roofed boardwalk kiosk, and a two-deck lake tour boat.
# Run: blender -b --factory-startup -P blender_cda_marina.py -- <out.bytes> [preview_dir]
# Output "FLHM" v1 (as blender_cda_resort.py), groups named "<piece>.<surface>":
#   cover.canvas / cover.under / cover.frame   local x 0..9 m out along the finger from the pier edge, y -3.25..3.25 across the slip, z up from the deck
#   kiosk.stucco / kiosk.roof / kiosk.trim / kiosk.dark                        centred, 3.6 m square, z up from the deck
#   tour.hull / tour.stripe / tour.white / tour.dark / tour.canopy / tour.deck  centred, x along the length (bow +x), 24 m, z up from the waterline
import bpy, struct, sys, math, os
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "cda-marina-kit.bytes"
PREVIEW = argv[1] if len(argv) > 1 else None

groups = {}

def poly(g, pts, away=None, n=None):
    p = [Vector(x) for x in pts]
    if n is None:
        n = Vector((0, 0, 0))
        for i in range(len(p)):
            a, b = p[i], p[(i + 1) % len(p)]
            n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
        if n.length < 1e-9: return
        n.normalize()
        if away is not None:
            c = sum(p, Vector()) / len(p)
            if n.dot(c - Vector(away)) < 0: p.reverse(); n = -n
    V, I = groups.setdefault(g, ([], [])); base = len(V)
    for q in p: V.append((q.x, q.y, q.z, n.x, n.y, n.z))
    for i in range(1, len(p) - 1): I += [base, base + i, base + i + 1]

def box(g, x0, x1, y0, y1, z0, z1, top=True, bottom=False):
    c = ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
    poly(g, [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], c)
    poly(g, [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], c)
    poly(g, [(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)], c)
    poly(g, [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], c)
    if top: poly(g, [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], c)
    if bottom: poly(g, [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], c)

def sheet(g_top, g_under, pts, up_hint):
    """A two-sided canvas panel: the top facing up_hint, the underside facing away."""
    poly(g_top, pts, tuple(Vector(pts[0]) - Vector(up_hint)))
    poly(g_under, pts, tuple(Vector(pts[0]) + Vector(up_hint)))

# ---- the slip cover -----------------------------------------------------------------------------------------------------------------------
L, HW, EAVE, RIDGE, VAL = 9.0, 3.25, 3.7, 5.2, 0.45
t = 0.06
for x in (0.25, L / 2, L - 0.15):                       # galvanised posts (shared with the neighbour slip in the row)
    for y in (-HW, HW):
        box("cover.frame", x - t, x + t, y - t, y + t, 0.0, EAVE)
for y in (-HW, HW):                                      # eave rails
    box("cover.frame", 0.0, L, y - t, y + t, EAVE - 0.12, EAVE)
for x in (0.0, L):                                       # rafters at the gable ends
    for sy in (-1, 1):
        a, b = Vector((x, sy * HW, EAVE)), Vector((x, 0, RIDGE))
        d = (b - a); n = Vector((0, 0, 1)).cross(d).cross(d).normalized() * 0.08
        poly("cover.frame", [tuple(a), tuple(b), tuple(b - n), tuple(a - n)], (x - 1, 0, 0))
        poly("cover.frame", [tuple(a), tuple(b), tuple(b - n), tuple(a - n)], (x + 1, 0, 0))
for sy in (-1, 1):                                       # the two roof planes, ridge along the slip, a little overhang at both ends
    sheet("cover.canvas", "cover.under", [(-0.2, sy * (HW + 0.05), EAVE), (L + 0.2, sy * (HW + 0.05), EAVE), (L + 0.2, 0, RIDGE), (-0.2, 0, RIDGE)],
          (0, sy * 0.6, 1))
for x, sx in ((-0.2, -1), (L + 0.2, 1)):                 # valance along each gable end: a fabric skirt under the rafters
    for sy in (-1, 1):
        sheet("cover.canvas", "cover.under", [(x, 0, RIDGE), (x, sy * HW, EAVE), (x, sy * HW, EAVE - VAL), (x, 0, RIDGE - VAL)], (sx, 0, 0))
for sy in (-1, 1):                                       # side valance along the eaves
    sheet("cover.canvas", "cover.under", [(-0.2, sy * (HW + 0.05), EAVE), (L + 0.2, sy * (HW + 0.05), EAVE), (L + 0.2, sy * (HW + 0.05), EAVE - VAL), (-0.2, sy * (HW + 0.05), EAVE - VAL)], (0, sy, 0))
box("cover.frame", -0.2, L + 0.2, -0.05, 0.05, RIDGE - 0.05, RIDGE + 0.08)   # ridge seam

# ---- the boardwalk kiosk --------------------------------------------------------------------------------------------------------------
K, KH, KO, KR = 1.8, 2.8, 0.45, 2.1
box("kiosk.stucco", -K, K, -K, K, 0.0, KH, top=False)
box("kiosk.trim", -K - 0.08, K + 0.08, -K - 0.08, K + 0.08, KH - 0.35, KH, top=False)
box("kiosk.stucco", -K - 0.1, K + 0.1, -K - 0.1, K + 0.1, 0.0, 0.25)
for ax in range(4):                                     # a window each side, a door on the first
    ang = ax * math.pi / 2; c, s = math.cos(ang), math.sin(ang)
    def R(u, v, z): return (c * (K + 0.03) - s * u, s * (K + 0.03) + c * u, z) if False else (c * (K + 0.02) + -s * u, s * (K + 0.02) + c * u, z)
    def Rt(u, z, d): return (c * (K + d) + -s * u, s * (K + d) + c * u, z)
    if ax == 0:
        poly("kiosk.trim", [Rt(-0.6, 0.0, 0.02), Rt(0.6, 0.0, 0.02), Rt(0.6, 2.15, 0.02), Rt(-0.6, 2.15, 0.02)], (0, 0, 1))
        poly("kiosk.dark", [Rt(-0.48, 0.0, 0.04), Rt(0.48, 0.0, 0.04), Rt(0.48, 2.05, 0.04), Rt(-0.48, 2.05, 0.04)], (0, 0, 1))
    else:
        poly("kiosk.trim", [Rt(-1.05, 0.9, 0.02), Rt(1.05, 0.9, 0.02), Rt(1.05, 2.2, 0.02), Rt(-1.05, 2.2, 0.02)], (0, 0, 1))
        poly("kiosk.dark", [Rt(-0.92, 1.0, 0.04), Rt(0.92, 1.0, 0.04), Rt(0.92, 2.1, 0.04), Rt(-0.92, 2.1, 0.04)], (0, 0, 1))
E = K + KO
corners = [(-E, -E), (E, -E), (E, E), (-E, E)]
apex = (0, 0, KH + KR)
for i in range(4):                                       # pyramid hip roof, terracotta, a dark soffit
    a, b = corners[i], corners[(i + 1) % 4]
    poly("kiosk.roof", [(a[0], a[1], KH), (b[0], b[1], KH), apex], (0, 0, KH))
poly("kiosk.dark", [(x, y, KH - 0.01) for (x, y) in corners], (0, 0, KH + 1))
box("kiosk.trim", -0.05, 0.05, -0.05, 0.05, KH + KR - 0.1, KH + KR + 0.7)   # finial

# ---- the tour boat ----------------------------------------------------------------------------------------------------------------------
BL, BB, FB = 24.0, 7.0, 1.5
half = BL / 2
outline = [(-half, -BB / 2), (half * 0.55, -BB / 2), (half * 0.86, -BB * 0.34), (half, 0), (half * 0.86, BB * 0.34), (half * 0.55, BB / 2), (-half, BB / 2)]
def scaled(pts, k, dx=0.0): return [(x * k + dx, y * k) for (x, y) in pts]
chine = [(x * 0.97, y * 0.88) for (x, y) in outline]
for i in range(len(outline)):                            # hull sides: white topsides, a navy boot stripe at the waterline
    a, b = outline[i], outline[(i + 1) % len(outline)]
    ca, cb = chine[i], chine[(i + 1) % len(outline)]
    if i == len(outline) - 1:   # transom
        poly("tour.white", [(ca[0], ca[1], -0.4), (cb[0], cb[1], -0.4), (b[0], b[1], FB), (a[0], a[1], FB)], (0, 0, 0.5))
        continue
    poly("tour.stripe", [(ca[0], ca[1], -0.4), (cb[0], cb[1], -0.4), (b[0], b[1], 0.45), (a[0], a[1], 0.45)], (0, 0, 0.5))
    poly("tour.hull", [(a[0], a[1], 0.45), (b[0], b[1], 0.45), (b[0], b[1], FB), (a[0], a[1], FB)], (0, 0, 0.5))
    poly("tour.stripe", [(a[0], a[1], FB - 0.05), (b[0], b[1], FB - 0.05), (b[0], b[1], FB + 0.12), (a[0], a[1], FB + 0.12)], (0, 0, 0.5))
poly("tour.deck", [(x, y, FB) for (x, y) in outline], (0, 0, 0))
# main cabin: white, a long dark window band, set in from the sides
CX0, CX1, CY, CH = -half + 1.2, half * 0.52, BB / 2 - 0.55, 2.45
box("tour.white", CX0, CX1, -CY, CY, FB, FB + CH, top=False)
for sy in (-1, 1):
    y = sy * (CY + 0.02)
    poly("tour.dark", [(CX0 + 0.6, y, FB + 0.95), (CX1 - 0.5, y, FB + 0.95), (CX1 - 0.5, y, FB + 2.15), (CX0 + 0.6, y, FB + 2.15)], (0, 0, FB + 1.5))
poly("tour.dark", [(CX1 + 0.02, -CY + 0.5, FB + 0.95), (CX1 + 0.02, CY - 0.5, FB + 0.95), (CX1 + 0.02, CY - 0.5, FB + 2.15), (CX1 + 0.02, -CY + 0.5, FB + 2.15)], (0, 0, FB + 1.5))
# upper deck: navy deck with white tables, a white rail, the wheelhouse forward, a canopy over the after half
UZ = FB + CH
box("tour.canopy", CX0 - 0.2, CX1 + 0.2, -CY - 0.2, CY + 0.2, UZ, UZ + 0.15)
for sy in (-1, 1):
    box("tour.white", CX0, CX1, sy * CY - 0.04, sy * CY + 0.04, UZ + 0.15, UZ + 1.1)
box("tour.white", CX0 - 0.04, CX0 + 0.04, -CY, CY, UZ + 0.15, UZ + 1.1)
for i in range(6):
    for sy in (-1, 1):
        x = CX0 + 1.4 + i * 1.9
        box("tour.white", x - 0.45, x + 0.45, sy * 1.5 - 0.45, sy * 1.5 + 0.45, UZ + 0.15, UZ + 0.9)
WX0 = CX1 - 3.2
box("tour.white", WX0, CX1 - 0.3, -1.6, 1.6, UZ + 0.15, UZ + 2.3, top=False)
poly("tour.dark", [(CX1 - 0.28, -1.4, UZ + 1.2), (CX1 - 0.28, 1.4, UZ + 1.2), (CX1 - 0.28, 1.4, UZ + 2.1), (CX1 - 0.28, -1.4, UZ + 2.1)], (0, 0, UZ + 1.5))
box("tour.canopy", WX0 - 0.3, CX1, -1.9, 1.9, UZ + 2.3, UZ + 2.45)
for x in (CX0 + 0.3, (CX0 + WX0) / 2):
    for sy in (-1, 1):
        box("tour.white", x - 0.06, x + 0.06, sy * (CY - 0.3) - 0.06, sy * (CY - 0.3) + 0.06, UZ + 0.15, UZ + 2.3)
box("tour.canopy", CX0 - 0.1, WX0 - 0.2, -CY - 0.1, CY + 0.1, UZ + 2.3, UZ + 2.42)
# bow deck rail
for i in range(len(outline) - 1):
    a, b = outline[i], outline[i + 1]
    if a[0] < half * 0.5 and b[0] < half * 0.5: continue
    poly("tour.white", [(a[0], a[1], FB), (b[0], b[1], FB), (b[0], b[1], FB + 0.9), (a[0], a[1], FB + 0.9)], (0, 0, FB))

# ---- write -------------------------------------------------------------------------------------------------------------------------------
with open(OUT, "wb") as f:
    f.write(b"FLHM"); f.write(struct.pack("<IB", 1, len(groups)))
    for name, (V, I) in groups.items():
        nb = name.encode(); f.write(struct.pack("<H", len(nb)) + nb)
        f.write(struct.pack("<I", len(V)))
        for v in V: f.write(struct.pack("<6f", *v))
        f.write(struct.pack("<I", len(I))); f.write(struct.pack("<%dI" % len(I), *I))
print("FLHM", OUT, {k: len(v[1]) // 3 for k, v in groups.items()})

# ---- preview: a covered slip row, two kiosks, the tour boat alongside (the photo 3 read) -------------------------------------------------
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    cols = {"canvas": (0.03, 0.20, 0.62, 1), "under": (0.02, 0.10, 0.30, 1), "frame": (0.75, 0.75, 0.73, 1), "stucco": (0.70, 0.63, 0.50, 1),
            "roof": (0.55, 0.16, 0.07, 1), "trim": (0.85, 0.84, 0.80, 1), "dark": (0.02, 0.025, 0.03, 1), "hull": (0.85, 0.85, 0.83, 1),
            "white": (0.85, 0.85, 0.83, 1), "stripe": (0.02, 0.04, 0.12, 1), "canopy": (0.02, 0.05, 0.16, 1), "deck": (0.35, 0.33, 0.30, 1)}
    mats = {}
    for k, c in cols.items():
        m = bpy.data.materials.new(k); m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = c
        m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.6; mats[k] = m
    def place(piece, loc, rot=0.0):
        for name, (V, I) in groups.items():
            if not name.startswith(piece + "."): continue
            me = bpy.data.meshes.new(name); me.from_pydata([v[:3] for v in V], [], [tuple(I[i:i + 3]) for i in range(0, len(I), 3)]); me.validate()
            me.materials.append(mats[name.split(".")[1]])
            ob = bpy.data.objects.new(name, me); ob.location = loc; ob.rotation_euler = (0, 0, rot); sc.collection.objects.link(ob)
    # dock: a main walk along y with slips both sides
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 0.2)); d = bpy.context.object; d.scale = (2.4, 80, 0.3); d.data.materials.append(mats["deck"])
    for j in range(10):
        y = -30 + j * 6.5
        for s in (-1, 1):
            place("cover", (s * 1.2, y, 0.35), 0 if s > 0 else math.pi)
            bpy.ops.mesh.primitive_cube_add(size=1, location=(s * 5.7, y + 3.25, 0.25)); f = bpy.context.object; f.scale = (9, 0.6, 0.2); f.data.materials.append(mats["deck"])
    place("kiosk", (0, 38, 0.35)); place("kiosk", (0, -36, 0.35))
    place("tour", (-24, 10, 0.0), math.pi / 2)
    bpy.ops.mesh.primitive_plane_add(size=2000, location=(0, 0, 0)); w = bpy.context.object
    wm = bpy.data.materials.new("water"); wm.use_nodes = True; wm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.02, 0.07, 0.12, 1)
    wm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.1; w.data.materials.append(wm)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sun.data.energy = 5.5; sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    wd = bpy.data.worlds.new("w"); sc.world = wd; wd.use_nodes = True
    wd.node_tree.nodes["Background"].inputs[0].default_value = (0.42, 0.58, 0.85, 1); wd.node_tree.nodes["Background"].inputs[1].default_value = 0.45
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "CYCLES"
    sc.view_settings.view_transform = "AgX"
    sc.render.resolution_x, sc.render.resolution_y = 1000, 700
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    for name, pos, aim, lens in [("row_low", (-30, -55, 9), (0, 5, 2), 30), ("row_high", (40, -60, 40), (0, 5, 0), 28)]:
        cam.location = pos; dvec = Vector(aim) - Vector(pos); cam.rotation_euler = dvec.to_track_quat("-Z", "Y").to_euler(); cam.data.lens = lens
        sc.render.filepath = os.path.join(PREVIEW, name + ".png"); bpy.ops.render.render(write_still=True)
