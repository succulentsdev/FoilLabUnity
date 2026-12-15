# blender_cda_marina.py: the Coeur d'Alene Resort marina kit, built procedurally in Blender: the blue peaked canvas slip cover (the
# marina's signature, a sawtooth of gables down every slip row), the terracotta-roofed boardwalk kiosk, and a two-deck lake tour boat.
# Run: blender -b --factory-startup -P blender_cda_marina.py -- <out_dir> [preview_dir]
# Output: three pieces, each a .glb (real materials + textures + UVs, imported by Editor/VenuePropImporter) and a .blend.
#   cover.canvas / cover.under / cover.frame   local x 0..9 m out along the finger from the pier edge, y -3.25..3.25 across the slip, z up from the deck
#   kiosk.stucco / kiosk.roof / kiosk.trim / kiosk.dark                        centred, 3.6 m square, z up from the deck
#   tour.hull / tour.stripe / tour.white / tour.dark / tour.canopy / tour.deck  centred, x along the length (bow +x), 24 m, z up from the waterline
import bpy, sys, math, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cda_lib
from cda_lib import groups, poly, box
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "cda_assets"      # output folder: cda_slip_cover / cda_kiosk / cda_tour_boat (.glb + .blend)
PREVIEW = argv[1] if len(argv) > 1 else None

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

# ---- build, export (one .glb + .blend per piece), preview -----------------------------------------------------------------------------------
os.makedirs(OUT, exist_ok=True)
for piece, name, shift, rot in (("cover", "cda_slip_cover", (-L / 2, 0, 0), True), ("kiosk", "cda_kiosk", (0, 0, 0), False), ("tour", "cda_tour_boat", (0, 0, 0), False)):
    objs = cda_lib.build(piece, shift=shift, rot90=rot)   # cover: centred, long axis on y (library: long axis along z after the glTF frame change)
    for o in objs: o.name = name + "_" + o.name
    cda_lib.export(objs, os.path.join(OUT, name + ".glb"), os.path.join(OUT, name + ".blend"))
if PREVIEW:
    # one rebuilt scene for the preview: a covered slip row, two kiosks, the tour boat alongside (the photo 3 read)
    for o in list(bpy.context.scene.objects): bpy.data.objects.remove(o, do_unlink=True)
    def place(piece, loc, rot=0.0, shift=(0, 0, 0), rot90=False):
        for ob in cda_lib.build(piece, shift=shift, rot90=rot90): ob.location = loc; ob.rotation_euler = (0, 0, rot)
    dk = cda_lib.material("deck")
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 0.2)); d = bpy.context.object; d.scale = (2.4, 80, 0.3); d.data.materials.append(dk)
    for j in range(10):
        y = -30 + j * 6.5
        for s_ in (-1, 1):
            place("cover", (s_ * (1.2 + L / 2), y, 0.35), 0, (0, 0, 0), False) if False else place("cover", (s_ * (1.2 + L / 2), y, 0.35), math.pi / 2 * 0 , (-L / 2, 0, 0), False)
            bpy.ops.mesh.primitive_cube_add(size=1, location=(s_ * (1.2 + L / 2), y + 3.25, 0.25)); f = bpy.context.object; f.scale = (L, 0.6, 0.2); f.data.materials.append(dk)
    place("kiosk", (0, 38, 0.35)); place("kiosk", (0, -36, 0.35)); place("tour", (-24, 10, 0.0), math.pi / 2)
    cda_lib.preview(PREVIEW, [("row_low", (-30, -55, 9), (0, 5, 2), 30), ("row_high", (40, -60, 40), (0, 5, 0), 28)])
