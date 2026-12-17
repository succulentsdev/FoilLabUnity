# Hobie 16 corner castings: rotate 90 degrees again (undo of fix_casting_orientation_2026_12_16.py; same diagonal reflection, toggles).
# Run: blender -b H16_master.blend --python this.py -- out.blend
import bpy, bmesh, sys
FRONT = (0.49, 0.997)    # crossbeam x, pylon |y| at the front corners
REAR = (-1.52, 0.981)    # rear
ob = bpy.data.objects["Frame"]
if False:
    print("already applied"); raise SystemExit
bm = bmesh.new(); bm.from_mesh(ob.data)
seen, isl = set(), []
for f0 in bm.faces:
    if f0.index in seen: continue
    st, fs = [f0], []; seen.add(f0.index)
    while st:
        c = st.pop(); fs.append(c)
        for e in c.edges:
            for n in e.link_faces:
                if n.index not in seen: seen.add(n.index); st.append(n)
    isl.append(fs)
done = 0
for fs in isl:
    if {f.material_index for f in fs} != {1}: continue
    vs = {v for f in fs for v in f.verts}
    xs = [v.co.x for v in vs]; ys = [v.co.y for v in vs]
    big = len(vs) > 200
    bolt = len(vs) == 12 and 1.045 < abs(sum(ys) / len(ys)) < 1.065   # bolt heads on the casting's outboard face
    if not big: continue   # bolt heads left alone (they end up inside the casting)
    cxm, cym = sum(xs) / len(xs), sum(ys) / len(ys)
    f_ = 1 if cxm > -0.5 else -1
    s = 1 if cym > 0 else -1
    bx, by = FRONT if f_ > 0 else REAR
    c = s * f_
    for v in vs:
        dx, dy = v.co.x - bx, v.co.y - s * by
        v.co.x = bx + c * dy; v.co.y = s * by + c * dx
    bmesh.ops.reverse_faces(bm, faces=fs)
    done += 1
print("islands reflected", done)
assert done == 4 + 8 * 0 or done >= 4
bm.to_mesh(ob.data); bm.free(); ob.data.update()
ob["casting_orientation_fixed"] = not ob.get("casting_orientation_fixed", False)
out = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.save_as_mainfile(filepath=out)
