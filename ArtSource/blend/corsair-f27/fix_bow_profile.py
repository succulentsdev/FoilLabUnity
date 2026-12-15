# F27 hull side profile -> technical drawing (level-corrected): the forefoot is fuller/deeper (keel keeps dropping to the stem, near-plumb
# stem below the waterline) and the bow sheer sits 0.04..0.11 m lower. Mid hull and stern already match (+-0.03 m). Bow only, x > 1.2.
import bpy, sys
import numpy as np
from mathutils import Vector
OB = bpy.data.objects
KX = [1.2, 1.8, 2.0, 2.4, 2.8, 3.2, 3.6, 3.8, 4.0, 4.3]
DK = [0.0, 0.0, 0.0, -0.032, -0.05, -0.072, -0.116, -0.147, -0.247, -0.247]   # drawing keel - model keel
SX = [1.2, 1.6, 2.4, 3.2, 3.6, 4.14, 4.3]
DS = [0.0, -0.044, -0.06, -0.063, -0.08, -0.11, -0.11]                          # drawing sheer - model gunwale
BX = [-0.2, 2.0, 2.4, 2.8, 3.2, 3.4, 3.6, 3.8, 4.0, 4.3]
BK = [-0.36, -0.297, -0.247, -0.203, -0.138, -0.098, -0.051, 0.012, 0.147, 0.147]  # model centreline keel
SOLD = [-0.2, 1.6, 2.4, 3.2, 3.6, 4.14]; SOLDZ = [0.93, 0.988, 1.018, 1.046, 1.066, 1.095]
ZB = 0.35
def dz(x, z):
    dk = np.interp(x, KX, DK); ds = np.interp(x, SX, DS)
    if dk == 0 and ds == 0: return 0.0
    zk = np.interp(x, BX, BK); so = np.interp(x, SOLD, SOLDZ)
    w1 = min(max((ZB - z) / (ZB - zk), 0.0), 1.0)
    w2 = min(max((z - ZB) / (so - ZB), 0.0), 1.0)
    return dk * w1 + ds * w2
def warp(o, keep=lambda p: True):
    mw = o.matrix_world; mwi = mw.inverted()
    for v in o.data.vertices:
        p = mw @ v.co
        if p.x > 1.2 and keep(p): v.co = mwi @ Vector((p.x, p.y, p.z + dz(p.x, p.z)))
    o.data.update()
def chain(o):
    while o:
        yield o.name; o = o.parent
EXCL = ("Pivot_Fold_Port", "Pivot_Fold_Stbd", "Pivot_Mast", "Pivot_Centerboard", "Pivot_Rudder", "Pivot_Rudder_Kickup", "Furler_Drum")
done = []
for o in list(OB):
    if o.type != 'MESH' or any(n in EXCL for n in chain(o)): continue
    if o.name == "Bowsprit": warp(o, lambda p: abs(p.y) < 0.5)
    elif o.name == "Rigging_Standing": warp_o = o   # handled below
    else: warp(o)
    done.append(o.name)
# forestay: its lower end follows the bow (weight 1 at the tack, 0 at the masthead)
r = OB["Rigging_Standing"]; mw = r.matrix_world; mwi = mw.inverted()
for v in r.data.vertices:
    p = mw @ v.co
    if p.x > 3.0: v.co = mwi @ Vector((p.x, p.y, p.z + dz(p.x, 1.0) * min(max((12.0 - p.z) / 10.8, 0.0), 1.0)))
r.data.update()
# furler drum sits on the stem
fd = OB["Furler_Drum"]; fd.location.z += dz(fd.matrix_world.translation.x, fd.matrix_world.translation.z)
bpy.context.view_layer.update()
print("WARPED", len(done), "FURLER", tuple(round(c, 3) for c in fd.matrix_world.translation))
bpy.ops.wm.save_as_mainfile(filepath=sys.argv[sys.argv.index("--") + 1])
