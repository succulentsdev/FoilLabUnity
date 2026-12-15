# Replace the lumpy Foredeck_Skin with one smooth lofted deck: a single crown that falls evenly from the cabin front to the stem, a plain
# circular camber to the sheer, and a slight outward flare of the deck edge where the hull meets the forward aka. Then re-seat the
# foredeck hardware on the new surface.
import bpy, bmesh, sys
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
OB = bpy.data.objects
sk = OB["Foredeck_Skin"]; mat = list(sk.data.materials)
dg = bpy.context.evaluated_depsgraph_get()
old = BVHTree.FromObject(sk, dg)
hullb = BVHTree.FromObject(OB['Hull'], dg)
def hz(x, y):
    r = hullb.ray_cast(Vector((x, y, 3.0)), Vector((0, 0, -1)))
    return None if r[0] is None else r[0].z
XS = 1.45   # seam: the hull is cut here and the new deck carries on from the hull's own cross-section
def ss(t): t = min(max(t, 0.0), 1.0); return t * t * (3 - 2 * t)
X0, X1, NX, NY = 1.30, 4.05, 66, 25
HBX = [1.30, 1.8, 2.0, 2.4, 2.8, 3.2, 3.6, 4.0, 4.05]
HBY = [1.03, 0.97, 0.93, 0.835, 0.74, 0.585, 0.41, 0.19, 0.03]
def hb(x):
    flare = 0.05 * ss((x - 1.4) / 0.3) * (1 - ss((x - 1.75) / 0.9))     # deck edge swells outward to meet the aka, then tapers away
    return float(np.interp(x, HBX, HBY)) + flare
def zc(x): return 0.985 + 0.325 * (1 - ss((x - 1.45) / 2.5)) ** 1.15 if x > 1.45 else 0.985 + 0.325 * ss((x - 1.3) / 0.15)        # crown: cabin-front height -> stem
def zr(x): return float(np.interp(x, [1.4, 2.4, 3.2, 4.05], [0.955, 0.96, 0.975, 0.985]))
def zs_an(x, y):
    u = min(abs(y) / hb(x), 1.0)
    uw = 0.56 + 0.44 * ss((x - 1.4) / 1.3)                 # the crown is only cabin-width at the rear and spreads to the full deck forward
    return zr(x) + (zc(x) - zr(x)) * (1 - ss(u / uw))
def zs(x, y):
    a = zs_an(x, y)
    hseam = hz(min(x, XS), y)
    if hseam is None or hseam < 0.7: return a
    if x <= XS: return hseam - 0.03 * (1 - ss((x - (XS - 0.05)) / 0.05))      # tucked just under the hull skin behind the seam
    return hseam + (a - hseam) * ss((x - XS) / 0.55)                    # then eases from the cabin/side-deck section into the foredeck crown
bm = bmesh.new(); V = []
for i in range(NX + 1):
    x = X0 + (X1 - X0) * i / NX; h = max(hb(x), 0.02); row = []
    for j in range(NY):
        y = h * (-1 + 2 * j / (NY - 1)); row.append(bm.verts.new((x, y, zs(x, y))))
    V.append(row)
for i in range(NX):
    for j in range(NY - 1):
        f = bm.faces.new((V[i][j], V[i][j + 1], V[i + 1][j + 1], V[i + 1][j])); f.smooth = True
for side in (0, NY - 1):                                                       # skirt tucks into the hull sheer
    for i in range(NX):
        a, b = V[i][side], V[i + 1][side]
        a2 = bm.verts.new((a.co.x, a.co.y * 0.94, a.co.z - 0.27)); b2 = bm.verts.new((b.co.x, b.co.y * 0.94, b.co.z - 0.27))
        f = bm.faces.new((a, b, b2, a2) if side == 0 else (b, a, a2, b2)); f.smooth = True
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
me = bpy.data.meshes.new("Foredeck_Skin"); bm.to_mesh(me); bm.free()
for m in mat: me.materials.append(m)
old_me = sk.data; sk.data = me; bpy.data.meshes.remove(old_me)

# the hull's own foredeck/topsides above z 0.72 forward of x 1.85 are replaced by the new deck: drop those faces (the deck skirt closes the edge)
hull = OB["Hull"]; bmh = bmesh.new(); bmh.from_mesh(hull.data); mwh = hull.matrix_world
kill = [f for f in bmh.faces if max((mwh @ v.co).x for v in f.verts) > XS and (mwh @ f.calc_center_median()).z > 0.72]
bmesh.ops.delete(bmh, geom=kill, context='FACES'); bmh.to_mesh(hull.data); bmh.free(); hull.data.update()
print("HULLFACES", len(kill))
# re-seat hardware that sat on the old skin: shift each vertex by (new - old surface) with a falloff above the deck
mw_new_bvh = None
dg = bpy.context.evaluated_depsgraph_get(); new = BVHTree.FromObject(sk, dg)
def surf(b, x, y):
    r = b.ray_cast(Vector((x, y, 3.0)), Vector((0, 0, -1)));  return None if r[0] is None else r[0].z
moved = []
for o in OB:
    if o.type != 'MESH' or o is sk or o.name in ("Hull",): continue
    ch = []; p = o
    while p: ch.append(p.name); p = p.parent
    if any(n in ("Pivot_Fold_Port", "Pivot_Fold_Stbd", "Pivot_Mast", "Pivot_Centerboard", "Pivot_Rudder", "Pivot_Rudder_Kickup", "Furler_Drum") for n in ch): continue
    mw = o.matrix_world; mwi = mw.inverted(); n = 0
    for v in o.data.vertices:
        p = mw @ v.co
        if p.x < 1.8 or abs(p.y) > 1.1: continue
        zo = surf(old, p.x, p.y); zn = surf(new, p.x, p.y)
        if zo is None or zn is None: continue
        h = p.z - zo
        if h < -0.02 or h > 0.5: continue
        w = 1.0 if h < 0.15 else max(0.0, 1 - (h - 0.15) / 0.35)
        d = (zn - zo) * w
        if abs(d) > 1e-4: v.co = mwi @ Vector((p.x, p.y, p.z + d)); n += 1
    if n: o.data.update(); moved.append((o.name, n))
print("RESEATED", moved)
fd = OB["Furler_Drum"]; t = fd.matrix_world.translation
zo, zn = surf(old, t.x, t.y), surf(new, t.x, t.y)
if zo is not None and zn is not None: fd.location.z += zn - zo
bpy.ops.wm.save_as_mainfile(filepath=sys.argv[sys.argv.index("--") + 1])
