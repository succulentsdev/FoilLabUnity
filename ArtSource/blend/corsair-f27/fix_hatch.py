# Replace Foredeck_Hatch with a low, smooth, rounded hatch that follows the deck surface (matches the reference: flat panel in a softly raised frame, no hard box edges).
import bpy, bmesh, sys, math
from mathutils import Vector
from mathutils.bvhtree import BVHTree
OB = bpy.data.objects
h = OB["Foredeck_Hatch"]; sk = OB["Foredeck_Skin"]
dg = bpy.context.evaluated_depsgraph_get(); bvh = BVHTree.FromObject(sk, dg)
cx, hx, hy, N = 2.45, 0.29, 0.235, 2.6
def surf(x, y):
    r = bvh.ray_cast(Vector((x, y, 3)), Vector((0, 0, -1))); return r[0].z
RI = 28; AN = 64
mats = list(h.data.materials); gi = [i for i, m in enumerate(mats) if "Glass" in m.name][0]; wi = 1 - gi if len(mats) == 2 else 0
bm = bmesh.new(); rings = []
def rad(t): return t
prof = lambda t: 0.0 if t >= 1 else (0.03 * (1 - ((t - 0.80) / 0.20) ** 2 ) if t > 0.80 else 0.03)   # rise over the outer 20 %, flat panel inside
for i in range(RI + 1):
    t = i / RI; ring = []
    for a in range(AN):
        th = 2 * math.pi * a / AN; c, s = math.cos(th), math.sin(th)
        ex = math.copysign(abs(c) ** (2 / N), c); ey = math.copysign(abs(s) ** (2 / N), s)       # superellipse = rounded rectangle
        x = cx + hx * t * ex; y = hy * t * ey
        z = surf(x, y) + (0.004 if t < 1 else -0.01) + (prof(t) if t < 1 else 0)
        ring.append(bm.verts.new(Vector((x, y, z))))
    rings.append(ring)
for i in range(RI):
    for a in range(AN):
        f = bm.faces.new((rings[i][a], rings[i][(a + 1) % AN], rings[i + 1][(a + 1) % AN], rings[i + 1][a]))
        f.material_index = gi if (i + 0.5) / RI < 0.78 else wi; f.smooth = True
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
if sum(f.normal.z for f in bm.faces) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
bm.transform(h.matrix_world.inverted()); bm.to_mesh(h.data); bm.free(); h.data.update()
for p in h.data.polygons: p.use_smooth = True
bpy.ops.wm.save_as_mainfile(filepath=sys.argv[sys.argv.index("--") + 1])
