"""Blender (background): Cougar Bay -> Assets/StreamingAssets/landmarks/cda-waterfront/cda-cougar-bay.glb + .json, master cougar_bay_master.blend.
  D:/Blender/blender.exe -b --python cougar_build.py
Reads data/cougar.json (cougar_prep.py). Pipeline-local metres (E, N, z up, z = 0 the lake at summer pool), baked into Unity world at export
exactly as the cda-west build does (common.AFF, x0.7). The .json carries the hull (marsh: keeps the game's props and bake trees out) and the
`carve` polygons the runtime (CdaCarve) uses to flood the marsh: ground lowered, DEM marked water, shore field rewritten so the channels are
deep enough to sail and the reed beds ground the boat."""
import bpy, json, math, os, random, sys
from mathutils import Matrix, Vector, geometry

HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(HERE, "..", "cda-nic-west"))
import importlib, kit
importlib.reload(kit)
from kit import Acc, mat_tex, mat_flat
from common import AFF, web

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "StreamingAssets", "landmarks", "cda-waterfront")
D = json.load(open(os.path.join(HERE, "data", "cougar.json")))
S = 0.7
a, b, c, d, tx, tz = (AFF[k] for k in ("a", "b", "c", "d", "tx", "tz"))
TO_UNITY = Matrix(((-a, -b, 0, -tx), (c, d, 0, tz), (0, 0, S, 0), (0, 0, 0, 1)))
rng = random.Random(1927)

scene = bpy.context.scene
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
for cname in [c.name for c in bpy.data.collections]: bpy.data.collections.remove(bpy.data.collections[cname])
coll = bpy.data.collections.new("COUGAR_BAY"); scene.collection.children.link(coll)
acc = Acc("cda-cougar-bay")

REED_SIDE = mat_tex("reeds_side", "grass_wall", 0.95)   # Grant's grass clump rendered into a 6 m x 2.6 m cut-out strip (make_grass_card.py)
_nt = REED_SIDE.node_tree; _rd = _nt.nodes.new("ShaderNodeMath"); _rd.operation = 'ROUND'   # Round -> glTF alphaMode MASK (cutout, no sorting)
_nt.links.new(_nt.nodes["Image Texture"].outputs["Alpha"], _rd.inputs[0]); _nt.links.new(_rd.outputs[0], _nt.nodes["Principled BSDF"].inputs["Alpha"])
REED_SIDE.blend_method = 'CLIP' if hasattr(REED_SIDE, "blend_method") else None
try: REED_SIDE.surface_render_method = 'DITHERED'
except Exception: pass
REED_TOP = mat_tex("reeds_top", "reeds_top", 0.95)
WOOD = mat_tex("wood_grey", "wood_grey", 0.9); ROT = mat_flat("pile_rot_top", (58, 50, 42), 0.95)
BLEACH = mat_flat("snag_bleached", (150, 144, 132), 0.9); BARK = mat_flat("log_bark_wet", (64, 54, 44), 0.85)
WIRE = mat_flat("dolphin_wire", (44, 40, 38), 0.6, 0.5); MUD = mat_flat("marsh_mud", (52, 50, 38), 0.95)


# ---- primitives ------------------------------------------------------------------------------------------------------------------------
def tube(p0, p1, r0, r1, m, n=8, cap=True, capm=None, tile=1.0):
    """Tapered cylinder along p0 -> p1 (any direction)."""
    p0, p1 = Vector(p0), Vector(p1); ax = (p1 - p0); L = ax.length
    if L < 1e-4: return
    ax.normalize(); up = Vector((0, 0, 1)) if abs(ax.z) < 0.95 else Vector((1, 0, 0))
    u = ax.cross(up).normalized(); v = ax.cross(u).normalized()
    ring = lambda p, r: [p + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * r for i in range(n)]
    A, B = ring(p0, r0), ring(p1, r1)
    for i in range(n):
        j = (i + 1) % n
        acc.quad(tuple(A[i]), tuple(A[j]), tuple(B[j]), tuple(B[i]), m, [(i / n * 2 * math.pi * r0 / tile, 0), (j / n * 2 * math.pi * r0 / tile if j else 2 * math.pi * r0 / tile, 0),
                                                                         (j / n * 2 * math.pi * r0 / tile if j else 2 * math.pi * r0 / tile, L / tile), (i / n * 2 * math.pi * r0 / tile, L / tile)])
    if cap:
        acc.face([tuple(q) for q in B], [(0.5 + 0.5 * math.cos(2 * math.pi * i / n), 0.5 + 0.5 * math.sin(2 * math.pi * i / n)) for i in range(n)], capm or m)


# ---- reed beds: a jagged reed wall at every edge (what you see from a boat: Grant's shoreline photo), a reed-top surface over the bed -------
def densify(ring, step=1.8):
    out = []
    for i in range(len(ring)):
        p, q = ring[i], ring[(i + 1) % len(ring)]; L = math.dist(p, q); k = max(1, int(L / step))
        for s in range(k): out.append((p[0] + (q[0] - p[0]) * s / k, p[1] + (q[1] - p[1]) * s / k))
    return out


def reed_ring(ring, outward_sign):
    P = densify(ring); n = len(P); u0 = 0.0
    tops = [1.6 + 0.8 * rng.random() for _ in range(n)]
    tops = [(tops[i - 1] + 2 * tops[i] + tops[(i + 1) % n]) / 4 for i in range(n)]            # a ragged but continuous skyline
    J = []
    for i in range(n):   # jitter along the edge normal so the wall is not a ruled line
        p0, p1 = P[i - 1], P[(i + 1) % n]; tx_, ty_ = p1[0] - p0[0], p1[1] - p0[1]; l = math.hypot(tx_, ty_) + 1e-9
        nx, ny = ty_ / l * outward_sign, -tx_ / l * outward_sign; j = rng.uniform(-1.6, 0.3)
        J.append((P[i][0] + nx * j, P[i][1] + ny * j))
    for i in range(n):
        A, B = J[i], J[(i + 1) % n]; L = math.dist(A, B); ta, tb = tops[i], tops[(i + 1) % n]
        uv = [(u0 / 6.0, 0), ((u0 + L) / 6.0, 0), ((u0 + L) / 6.0, (tb + 0.15) / 2.75), (u0 / 6.0, (ta + 0.15) / 2.75)]
        acc.quad((A[0], A[1], -0.15), (B[0], B[1], -0.15), (B[0], B[1], tb), (A[0], A[1], ta), REED_SIDE, uv)            # both faces: no culling holes
        acc.quad((B[0], B[1], -0.15), (A[0], A[1], -0.15), (A[0], A[1], ta), (B[0], B[1], tb), REED_SIDE, [uv[1], uv[0], uv[3], uv[2]])
        acc.quad((A[0], A[1], -1.3), (B[0], B[1], -1.3), (B[0], B[1], -0.15), (A[0], A[1], -0.15), MUD)                  # muddy root mat below the waterline
        u0 += L
    return J, tops


def reed_bed(outer, holes):
    Jo, to = reed_ring(outer, +1)
    rings = [Jo]
    for h in holes: Jh, _ = reed_ring(h, -1); rings.append(Jh)
    ztop = 1.0
    tris = geometry.tessellate_polygon([[Vector((p[0], p[1], 0)) for p in r] for r in rings])
    flat = [p for r in rings for p in r]
    for t in tris:
        P = [flat[i] for i in t]
        acc.tri((P[0][0], P[0][1], ztop), (P[1][0], P[1][1], ztop), (P[2][0], P[2][1], ztop), REED_TOP, [(P[k][0] / 4, P[k][1] / 4) for k in range(3)])
    # emergent cattail / reed tufts standing off the wall in the shallows
    for i in range(0, len(Jo), 9):
        if True: continue   # replaced by the grass clumps
        p0, p1 = Jo[i - 1], Jo[(i + 1) % len(Jo)]; tx_, ty_ = p1[0] - p0[0], p1[1] - p0[1]; l = math.hypot(tx_, ty_) + 1e-9
        o = rng.uniform(1.0, 3.0); cx, cy = Jo[i][0] + ty_ / l * o, Jo[i][1] - tx_ / l * o; r = rng.uniform(0.5, 1.1); h = rng.uniform(1.1, 1.9)
        for k in range(3):
            ang = k * math.pi / 3 + rng.random(); dx, dy = math.cos(ang) * r, math.sin(ang) * r
            uv = [(0, 0), (r * 2 / 3.0, 0), (r * 2 / 3.0, 0.97), (0, 0.97)]
            acc.quad((cx - dx, cy - dy, -0.1), (cx + dx, cy + dy, -0.1), (cx + dx, cy + dy, h), (cx - dx, cy - dy, h), REED_SIDE, uv)
            acc.quad((cx + dx, cy + dy, -0.1), (cx - dx, cy - dy, -0.1), (cx - dx, cy - dy, h), (cx + dx, cy + dy, h), REED_SIDE, uv)


for isl in D["islands"]: reed_bed([tuple(p) for p in isl["outer"]], [[tuple(p) for p in h] for h in isl["holes"]])

# ---- old log-boom pilings: weathered, leaning, some snapped short, rotten tops; 3-pile dolphins wrapped with wire ------------------------
for (e, n) in D["piles"]:
    r = rng.uniform(0.16, 0.23); h = rng.choice((rng.uniform(0.3, 1.0), rng.uniform(1.0, 2.2), rng.uniform(2.0, 3.4)))
    lx, ly = rng.gauss(0, 0.05), rng.gauss(0, 0.05)
    tube((e, n, -3.5), (e + lx * (h + 3.5), n + ly * (h + 3.5), h), r, r * rng.uniform(0.8, 0.95), WOOD, 8, True, ROT)
for (e, n) in D["dolphins"]:
    h = rng.uniform(1.8, 3.2); top = (e, n, h)
    for k in range(3):
        ang = k * 2 * math.pi / 3 + rng.random() * 0.3
        tube((e + math.cos(ang) * 0.9, n + math.sin(ang) * 0.9, -3.5), (e + math.cos(ang) * 0.25, n + math.sin(ang) * 0.25, h - rng.uniform(0, 0.35)), 0.21, 0.19, WOOD, 8, True, ROT)
    tube((e, n, h - 0.75), (e, n, h - 0.55), 0.52, 0.5, WIRE, 10, False)

# ---- deadwood: floating / half-sunk logs (some with root wads), bleached standing snags, stumps ---------------------------------------
for L_ in D["logs"]:
    e, n, yaw, L, r, sink = L_["e"], L_["n"], L_["yaw"], L_["L"], L_["r"], L_["sink"]
    zc = r * (1 - 2 * sink); dx, dy = math.cos(yaw) * L / 2, math.sin(yaw) * L / 2; tilt = rng.uniform(-0.25, 0.15)
    p0 = (e - dx, n - dy, zc + tilt * r); p1 = (e + dx, n + dy, zc - tilt * r)
    tube(p0, p1, r, r * 0.8, BARK if rng.random() < 0.6 else WOOD, 8, True, BLEACH)
    if rng.random() < 0.3:   # root wad at the thick end
        for k in range(6):
            ang = k * math.pi / 3 + rng.random() * 0.5; rr = r * rng.uniform(2.0, 3.2)
            v = Vector((math.cos(yaw), math.sin(yaw), 0)); w = Vector((-math.sin(yaw), math.cos(yaw), 0))
            tip = Vector(p0) - v * rng.uniform(0.3, 0.8) + (w * math.cos(ang) + Vector((0, 0, 1)) * math.sin(ang)) * rr
            tube(p0, tuple(tip), r * 0.35, r * 0.08, BARK, 5, False)
for s in D["snags"]:
    e, n, h, r, lean, yaw = s["e"], s["n"], s["h"], s["r"], s["lean"], s["yaw"]
    top = (e + math.cos(yaw) * lean * h, n + math.sin(yaw) * lean * h, h)
    tube((e, n, -1.0), top, r, r * 0.35, BLEACH, 7, True, ROT)
    for k in range(rng.randint(1, 4)):
        t = rng.uniform(0.45, 0.85); p = (e + (top[0] - e) * t, n + (top[1] - n) * t, -1.0 + (h + 1.0) * t); ang = rng.random() * 6.28
        tube(p, (p[0] + math.cos(ang) * rng.uniform(0.6, 1.8), p[1] + math.sin(ang) * rng.uniform(0.6, 1.8), p[2] + rng.uniform(0.2, 0.9)), r * 0.3, r * 0.08, BLEACH, 5, False)
for s in D["stumps"]:
    e, n, r = s["e"], s["n"], s["r"]
    tube((e, n, -0.8), (e, n, rng.uniform(0.3, 0.8)), r, r * 0.9, BLEACH, 9, True, ROT)
    for k in range(5):
        ang = s["yaw"] + k * 1.25
        tube((e, n, 0.1), (e + math.cos(ang) * r * 3, n + math.sin(ang) * r * 3, -0.5), r * 0.3, r * 0.1, BARK, 5, False)

# ---- tall grass clumps: Grant's ArtSource/VenueProps/Grass+Set.blend (Grass_Pampas, 144 real blades, 23k tris), decimated to ~2.5k tris,
# normalised to base 0 / height 1 and recoloured with a height gradient (its own DC/N textures were not shipped with the blend).
GRASS_BLEND = os.path.abspath(os.path.join(ROOT, "..", "ArtSource", "VenueProps", "Grass+Set.blend"))
GRASS = mat_tex("grass_blade", "grass_blade", 0.8)
CLUMP = []
if os.path.exists(GRASS_BLEND) and D.get("grass"):
    with bpy.data.libraries.load(GRASS_BLEND, link=False) as (src, dst): dst.objects = ["Grass_Pampas"]
    g = dst.objects[0]; scene.collection.objects.link(g)
    dm = g.modifiers.new("dec", 'DECIMATE'); dm.ratio = 0.045
    ev = g.evaluated_get(bpy.context.evaluated_depsgraph_get()); gm = ev.to_mesh(); gm.transform(g.matrix_world)
    zs = [v.co.z for v in gm.vertices]; z0, z1 = min(zs), max(zs); cx = sum(v.co.x for v in gm.vertices) / len(zs); cy = sum(v.co.y for v in gm.vertices) / len(zs)
    H = z1 - z0
    P = [((v.co.x - cx) / H, (v.co.y - cy) / H, (v.co.z - z0) / H) for v in gm.vertices]
    par = list(range(len(P)))   # blades = connected pieces; keep ~45% of them (the clump stays full-looking, at under half the triangles)
    def fnd(i):
        while par[i] != i: par[i] = par[par[i]]; i = par[i]
        return i
    for poly in gm.polygons:
        r0 = fnd(poly.vertices[0])
        for vi in poly.vertices[1:]: par[fnd(vi)] = r0
    keep = {}; krng = random.Random(5)
    for poly in gm.polygons:
        r0 = fnd(poly.vertices[0])
        if r0 not in keep: keep[r0] = krng.random() < 0.45
        if keep[r0]: CLUMP.append(list(poly.vertices))
    used = sorted({i for f in CLUMP for i in f}); remap = {o: k for k, o in enumerate(used)}
    P = [P[i] for i in used]; CLUMP = [[remap[i] for i in f] for f in CLUMP]
    ev.to_mesh_clear(); bpy.data.objects.remove(g)
    CHUNKS = {}   # 80 m chunks -> separate glb nodes, so CdaWaterfront's LOD cells cull them; vertices shared within a clump
    for (e, n, yaw, h) in D["grass"]:
        GV, GF, GU = CHUNKS.setdefault((math.floor(e / 80), math.floor(n / 80)), ([], [], []))
        cs, sn = math.cos(yaw), math.sin(yaw); sx = rng.uniform(0.8, 1.15) * h; zb = -0.25; b = len(GV)
        GV += [(e + (x * cs - y * sn) * sx, n + (x * sn + y * cs) * sx, zb + z * h) for (x, y, z) in P]
        GF += [tuple(b + i for i in f) for f in CLUMP]; GU += [[(0.5, P[i][2]) for i in f] for f in CLUMP]
    print("GRASS clumps", len(D["grass"]), "tris/clump", sum(len(f) - 2 for f in CLUMP), "chunks", len(CHUNKS), "verts", sum(len(c[0]) for c in CHUNKS.values()))

# ---- build, save, export -------------------------------------------------------------------------------------------------------------
ob = acc.build(coll)
print("COUGAR faces", len(acc.f), "mats", len(acc.mats), "piles", len(D["piles"]), "dolphins", len(D["dolphins"]), "logs", len(D["logs"]), "snags", len(D["snags"]))
exp = [ob]
for (ci, cj), (GV, GF, GU) in (CHUNKS.items() if CLUMP else []):
    gme = bpy.data.meshes.new(f"cougar-grass {ci},{cj}"); gme.from_pydata(GV, [], GF); gme.materials.append(GRASS); gme.shade_smooth()
    uvl = gme.uv_layers.new(name="UVMap")
    for poly, uvs in zip(gme.polygons, GU):
        for li, uv in zip(poly.loop_indices, uvs): uvl.data[li].uv = uv
    gob = bpy.data.objects.new(gme.name, gme); coll.objects.link(gob); exp.append(gob)
bpy.ops.object.select_all(action='DESELECT')
for src_ob in exp:
    me = src_ob.data.copy(); me.transform(TO_UNITY)
    o2 = bpy.data.objects.new(src_ob.name + "_u", me); coll.objects.link(o2); o2.select_set(True); bpy.context.view_layer.objects.active = o2
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "cougar_bay_master.blend"), compress=True)
os.makedirs(OUT, exist_ok=True)
path = os.path.join(OUT, "cda-cougar-bay.glb")
bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=False, export_materials='EXPORT',
                          export_image_format='AUTO', export_cameras=False, export_lights=False, export_animations=False, export_extras=False,
                          export_texcoords=True, export_normals=True)
hull = [round(v, 2) for p in D["marsh"] for v in web(*p)]
json.dump(dict(version=1, affine=AFF, hulls=[dict(name="Cougar Bay marsh", kind="ground", hull=hull, z0=-1.3, z1=2.3)], carve=D["carve"]),
          open(os.path.join(OUT, "cda-cougar-bay.json"), "w"))
print("WROTE", path)
