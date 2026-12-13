# blender_cda_resort.py: the Coeur d'Alene Resort Lake Tower as a hero mesh, built procedurally in Blender.
# Run: blender -b --factory-startup -P blender_cda_resort.py -- <out.bytes> [preview.png]
# Facts (OSM way 1068866013, sah-archipedia, Wikipedia): 18 storeys, 65.8 m, footprint ~50 m E-W x 20 m N-S, R.G. Nelson's
# staggered bays each capped by a steep gable-ended polished copper roof, the gables facing the lake (south).
# Local frame: x east along the long axis, y north, z up, metres, origin at the footprint centre on the ground. Symmetric in x and y.
# Output "FLHM" v1 (little-endian): u8 groups; per group: u16 name len, name, u32 nv, nv x (3 f32 pos, 3 f32 normal), u32 ni, ni x u32.
# Groups: facade (window-wall, the shader's facade projection), stone (solid precast: piers, gable ends, cornices),
# copper (roofs), dark (recessed lobby glass, soffits).
import bpy, bmesh, struct, sys, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "cda-resort.bytes"
PNG = argv[1] if len(argv) > 1 else None

FL = 3.2          # storey height
LOBBY = 6.0       # double-height lobby band
HALF_W = 10.0     # half depth (N-S)
# bays west -> east: (x0, x1, storeys, depth factor, setback of the face from the footprint edge)
BAYS = [(-25.0, -16.5, 12, 0.80, 0.0), (-16.5, -7.0, 15, 0.92, 0.0), (-7.0, 7.0, 18, 1.0, 0.0), (7.0, 16.5, 15, 0.92, 0.0), (16.5, 25.0, 12, 0.80, 0.0)]
PITCH = math.radians(52)
OVER = 0.7

groups = {k: ([], []) for k in ("facade", "stone", "copper", "dark")}

def poly(g, pts, n=None):
    """Flat convex polygon, fan-triangulated, with its own normal (from the winding when n is None)."""
    V, I = groups[g]
    p = [Vector(x) for x in pts]
    if n is None:
        n = (p[1] - p[0]).cross(p[2] - p[0])
        if n.length < 1e-9: return
        n.normalize()
    base = len(V)
    for q in p: V.append((q.x, q.y, q.z, n.x, n.y, n.z))
    for i in range(1, len(p) - 1): I += [base, base + i, base + i + 1]

def box(g, x0, x1, y0, y1, z0, z1, top=True, bottom=False):
    poly(g, [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)])          # south (-y)
    poly(g, [(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)])          # north
    poly(g, [(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)])          # west
    poly(g, [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)])          # east
    if top: poly(g, [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)])
    if bottom: poly(g, [(x0, y1, z0), (x1, y1, z0), (x1, y0, z0), (x0, y0, z0)])

for i, (x0, x1, st, df, _) in enumerate(BAYS):
    hw = HALF_W * df
    eave = LOBBY + (st - 1) * FL
    # lobby: recessed dark glass band behind precast piers
    box("dark", x0 + 0.8, x1 - 0.8, -hw + 0.8, hw - 0.8, -2.0, LOBBY, top=False)
    n_piers = max(2, int((x1 - x0) / 4.5) + 1)
    for k in range(n_piers):
        px = x0 + (x1 - x0) * k / (n_piers - 1)
        for sy in (-1, 1):
            box("stone", px - 0.45, px + 0.45, sy * hw - 0.45 - (0 if sy > 0 else 0), sy * hw + 0.45, -2.0, LOBBY, top=False)
    # the window wall above the lobby
    box("facade", x0, x1, -hw, hw, LOBBY, eave, top=False)
    # precast corner piers full height (the vertical lines of the staggered bays)
    for cx in (x0, x1):
        for sy in (-1, 1):
            box("stone", cx - 0.55, cx + 0.55, sy * hw - 0.55, sy * hw + 0.55, LOBBY, eave + 0.6, top=True)
    # floor-slab bands every other storey: thin precast ledges that catch the light
    for s in range(0, st, 2):
        z = LOBBY + s * FL
        box("stone", x0 - 0.25, x1 + 0.25, -hw - 0.25, hw + 0.25, z - 0.18, z + 0.18)
    # cornice
    box("stone", x0 - 0.45, x1 + 0.45, -hw - 0.45, hw + 0.45, eave, eave + 0.9)
    # steep gable roof, ridge running N-S so the gables face the lake; copper planes on the east / west slopes
    ze = eave + 0.9
    half = (x1 - x0) / 2 + OVER; xm = (x0 + x1) / 2
    rise = half * math.tan(PITCH); zr = ze + rise
    ya, yb = -hw - OVER, hw + OVER
    poly("copper", [(xm - half, ya, ze), (xm, ya, zr), (xm, yb, zr), (xm - half, yb, ze)])   # west slope (normal up-west)
    poly("copper", [(xm + half, yb, ze), (xm, yb, zr), (xm, ya, zr), (xm + half, ya, ze)])   # east slope
    poly("dark", [(xm - half, yb, ze), (xm + half, yb, ze), (xm + half, ya, ze), (xm - half, ya, ze)])   # soffit
    # gable ends (precast, set back under the overhang), with a dark lunette window
    for sy in (-1, 1):
        y = sy * (hw + 0.1)
        tri = [(xm - half + OVER, y, ze), (xm + half - OVER, y, ze), (xm, y, ze + (half - OVER) * math.tan(PITCH))]
        if sy < 0: poly("stone", tri)
        else: poly("stone", [tri[1], tri[0], tri[2]])
        wh = (half - OVER) * 0.35; wz = ze + 1.0
        win = [(xm - wh, y + sy * 0.05, wz), (xm + wh, y + sy * 0.05, wz), (xm, y + sy * 0.05, wz + wh * math.tan(PITCH) * 1.2)]
        if sy < 0: poly("dark", win)
        else: poly("dark", [win[1], win[0], win[2]])
    # copper ridge cap
    box("copper", xm - 0.25, xm + 0.25, ya, yb, zr - 0.1, zr + 0.35)

# ---- write -------------------------------------------------------------------------------------------------------------------------------
with open(OUT, "wb") as f:
    f.write(b"FLHM"); f.write(struct.pack("<IB", 1, len(groups)))
    for name, (V, I) in groups.items():
        nb = name.encode(); f.write(struct.pack("<H", len(nb)) + nb)
        f.write(struct.pack("<I", len(V)))
        for v in V: f.write(struct.pack("<6f", *v))
        f.write(struct.pack("<I", len(I))); f.write(struct.pack("<%dI" % len(I), *I))
print("FLHM", OUT, {k: (len(v[0]), len(v[1]) // 3) for k, v in groups.items()})

# ---- optional preview render (the check that the massing reads right) --------------------------------------------------------------------
if PNG:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cols = {"facade": (0.30, 0.32, 0.34, 1), "stone": (0.62, 0.58, 0.52, 1), "copper": (0.55, 0.30, 0.15, 1), "dark": (0.03, 0.04, 0.05, 1)}
    for name, (V, I) in groups.items():
        me = bpy.data.meshes.new(name)
        me.from_pydata([v[:3] for v in V], [], [tuple(I[i:i + 3]) for i in range(0, len(I), 3)])
        me.validate(); ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
        mat = bpy.data.materials.new(name); mat.use_nodes = True
        bsdf = mat.node_tree.nodes["Principled BSDF"]; bsdf.inputs["Base Color"].default_value = cols[name]
        bsdf.inputs["Metallic"].default_value = 0.8 if name == "copper" else 0.0
        bsdf.inputs["Roughness"].default_value = 0.35 if name == "copper" else 0.7
        me.materials.append(mat)
    sc = bpy.context.scene
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.location = (-75, -150, 30); cam.rotation_euler = (math.radians(82), 0, math.radians(-26)); cam.data.lens = 35
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sun.data.energy = 4; sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-40))
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.45, 0.6, 0.8, 1)
    sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "CYCLES"
    sc.render.resolution_x, sc.render.resolution_y = 960, 720; sc.render.filepath = PNG
    bpy.ops.render.render(write_still=True)
