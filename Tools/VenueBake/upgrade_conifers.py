"""upgrade_conifers.py - volumetric upgrade of the card-built conifers (Blender 4.2+ / 5.x, background mode).

  blender -b -P Tools/VenueBake/upgrade_conifers.py -- --src douglasfir.glb --out upgraded/douglasfir.glb --species douglas_fir --lods 3
  blender -b -P Tools/VenueBake/upgrade_conifers.py -- --src firtreespack_withLOD0.glb --out upgraded/firtreespack_withLOD0.glb --mode pack

Originals are only read. Two modes:

  cards  (douglasfir, Sprucepine: ~100 flat branch cards on a trunk)
    * cards under 120 verts get one subdivision; each card is drooped (quadratic along its length, less toward the leader), cupped
      across its width, and given its own random pitch / roll about where it meets the trunk, so tiers stop reading as flat plates
    * all foliage joins into ONE mesh with the bark (two material slots: bark, foliage); LOD0 / LOD1 / LOD2 are the same tree
      decimated 1.0 / 0.55 / 0.30 (bark 1.0 / 0.6 / 0.4), named <species>_LOD0.._LOD2
  pack   (firtreespack: already volumetric geometry with its own LOD0-3 and billboards)
    * topology and node names are kept; only normals and vertex colour are rewritten

  both modes, per LOD mesh
    * a smooth outer-canopy envelope (surface of revolution fitted to the foliage) is built as a proxy; foliage vertex normals become
      0.65 x the envelope's normal (nearest surface, BVH) + 0.35 x the card's own, so sun wraps round the crown as one volume
    * COLOR_0 = (1, 1, 1, AO): AO 0.18 in the inner core / at the trunk, rising to 1.0 at the outer needle tips (smoothstep of
      radius / envelope radius); bark is darkened where the canopy is deep around it
"""
import bpy, bmesh, sys, math, random
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

W_ENV = 0.65          # share of envelope normal in the foliage normal
AO_MIN, AO_MAX = 0.18, 1.0
DROOP = 0.18          # card tip falls this fraction of its length
CUP = 0.30
PITCH, ROLL = 7.0, 5.0   # degrees, +-


def args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    d = {"lods": "3", "mode": "cards", "species": "tree", "seed": "11"}
    for i in range(0, len(a) - 1, 2):
        d[a[i].lstrip("-")] = a[i + 1]
    return d


def smoothstep(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def is_bark(mat):
    return mat is not None and "bark" in mat.name.lower()


def world_mesh(ob):
    me = ob.data.copy()
    me.transform(ob.matrix_world)
    while me.color_attributes:
        me.color_attributes.remove(me.color_attributes[0])
    return me


class Envelope:
    """Radius of the foliage as a function of height, about a vertical axis (x0, y0), and a proxy mesh of it."""

    def __init__(self, pts, axis_xy, bins=24):
        self.axis = axis_xy
        zs = [p.z for p in pts]
        self.z0, self.z1 = min(zs), max(zs)
        h = max(self.z1 - self.z0, 1e-6)
        buckets = [[] for _ in range(bins)]
        for p in pts:
            i = min(bins - 1, int((p.z - self.z0) / h * bins))
            buckets[i].append(math.hypot(p.x - axis_xy[0], p.y - axis_xy[1]))
        prof = []
        for b in buckets:
            b.sort()
            prof.append(b[int(0.92 * (len(b) - 1))] if b else 0.0)
        for _ in range(3):   # smooth, then taper to a point at the leader
            prof = [(prof[max(0, i - 1)] + 2 * prof[i] + prof[min(bins - 1, i + 1)]) / 4 for i in range(bins)]
        prof[-1] *= 0.35
        self.prof, self.bins, self.h = prof, bins, h
        self.rmax = max(prof)

    def r(self, z):
        f = (z - self.z0) / self.h * self.bins - 0.5
        i = max(0, min(self.bins - 1, int(math.floor(f))))
        j = min(self.bins - 1, i + 1)
        t = max(0.0, min(1.0, f - i))
        return self.prof[i] * (1 - t) + self.prof[j] * t

    def proxy_bvh(self, segs=20):
        bm = bmesh.new()
        rings = []
        for i in range(self.bins + 1):
            z = self.z0 + self.h * i / self.bins
            r = self.r(z) if 0 < i < self.bins else (self.prof[0] * 0.6 if i == 0 else 0.03 * self.rmax)
            rings.append([bm.verts.new((self.axis[0] + r * math.cos(2 * math.pi * k / segs),
                                         self.axis[1] + r * math.sin(2 * math.pi * k / segs), z)) for k in range(segs)])
        for i in range(self.bins):
            for k in range(segs):
                a, b = rings[i][k], rings[i][(k + 1) % segs]
                c, d = rings[i + 1][(k + 1) % segs], rings[i + 1][k]
                bm.faces.new((a, b, c, d))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        me = bpy.data.meshes.new("canopy_envelope")
        bm.to_mesh(me); bm.free()
        ob = bpy.data.objects.new("canopy_envelope_proxy", me)
        bpy.context.scene.collection.objects.link(ob)   # proxy only: never exported
        dg = bpy.context.evaluated_depsgraph_get()
        return BVHTree.FromObject(ob, dg), ob


def bake_normals_and_ao(me, env, bvh, tree_h):
    """Foliage verts: blended envelope normals + radial AO; bark verts: canopy-depth AO. Writes COLOR_0 (alpha = AO)."""
    me.update()
    foliage = [False] * len(me.vertices)
    for p in me.polygons:
        mat = me.materials[p.material_index] if p.material_index < len(me.materials) else None
        if not is_bark(mat):
            for v in p.vertices:
                foliage[v] = True
    normals = [None] * len(me.vertices)
    ao = [1.0] * len(me.vertices)
    ax = env.axis
    for v in me.vertices:
        co = v.co
        if foliage[v.index]:
            loc, n_env, _, _ = bvh.find_nearest(co)
            n0 = v.normal.copy()
            if n_env is not None:
                if n0.dot(n_env) < 0:
                    n0 = -n0
                n = (n_env * W_ENV + n0 * (1 - W_ENV)).normalized()
            else:
                n = n0
            normals[v.index] = n
            q = math.hypot(co.x - ax[0], co.y - ax[1]) / max(env.r(co.z), 1e-4)
            ao[v.index] = AO_MIN + (AO_MAX - AO_MIN) * smoothstep(0.12, 0.92, q)
        else:
            normals[v.index] = v.normal.copy()
            depth = env.r(co.z) / max(env.rmax, 1e-4) if env.z0 <= co.z <= env.z1 else 0.0
            ao[v.index] = 1.0 - 0.7 * smoothstep(0.1, 0.8, depth)
    me.normals_split_custom_set_from_vertices([tuple(n) for n in normals])
    ca = me.color_attributes.new("Color", 'FLOAT_COLOR', 'POINT')
    ca.data.foreach_set("color", [c for a in ao for c in (1.0, 1.0, 1.0, a)])
    me.color_attributes.active_color = ca
    me.color_attributes.render_color_index = 0


def decimate(me, ratio, name):
    if ratio >= 0.999:
        return me.copy()
    ob = bpy.data.objects.new(name, me.copy())
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    m = ob.modifiers.new("dec", 'DECIMATE'); m.ratio = ratio; m.use_collapse_triangulate = True
    out = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(ob)
    return out


def join_meshes(parts, mats, name):
    """parts: [(mesh, material_index)] -> one triangulated mesh with material slots `mats`."""
    bm = bmesh.new()
    for me, mi in parts:
        t = bmesh.new(); t.from_mesh(me)
        for f in t.faces:
            f.material_index = mi
        bmesh.ops.triangulate(t, faces=t.faces[:])
        t.to_mesh(me); t.free()
        bm.from_mesh(me)
    out = bpy.data.meshes.new(name)
    bm.to_mesh(out); bm.free()
    for m in mats:
        out.materials.append(m)
    return out


def card_species(d):
    rng = random.Random(int(d["seed"]))
    objs = [o for o in bpy.data.objects if o.type == 'MESH']
    foliage_objs = [o for o in objs if not is_bark(o.material_slots[0].material if o.material_slots else None)]
    bark_objs = [o for o in objs if is_bark(o.material_slots[0].material if o.material_slots else None)]
    bark_mat = bark_objs[0].material_slots[0].material
    fol_mat = foliage_objs[0].material_slots[0].material
    trunk = max(bark_objs, key=lambda o: o.dimensions.z)
    tv = [trunk.matrix_world @ v.co for v in trunk.data.vertices]
    allz = [p.z for p in tv]
    zmin, zmax = min(allz), max(allz)
    tree_h = zmax - zmin

    def axis_xy(z):
        near = [p for p in tv if abs(p.z - z) < 0.06 * tree_h] or tv
        return (sum(p.x for p in near) / len(near), sum(p.y for p in near) / len(near))

    fol_me = []
    for o in foliage_objs:
        me = world_mesh(o)
        if len(me.vertices) < 120:
            bm = bmesh.new(); bm.from_mesh(me)
            bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, use_grid_fill=True)
            bm.to_mesh(me); bm.free()
        co = [v.co.copy() for v in me.vertices]
        zc = sum(c.z for c in co) / len(co)
        ax = axis_xy(zc)
        cx = sum(c.x for c in co) / len(co) - ax[0]; cy = sum(c.y for c in co) / len(co) - ax[1]
        rl = math.hypot(cx, cy)
        rad = Vector((cx / rl, cy / rl, 0.0)) if rl > 1e-4 else Vector((1.0, 0.0, 0.0))
        tang = Vector((0, 0, 1)).cross(rad)
        piv = min(co, key=lambda c: math.hypot(c.x - ax[0], c.y - ax[1]))
        L = max(max((c - piv).dot(rad) for c in co), 1e-3)
        zf = max(0.0, min(1.0, (zc - zmin) / tree_h))
        k = DROOP * (1.0 - 0.6 * zf * zf)
        new = []
        for c in co:
            s = max(0.0, (c - piv).dot(rad)) / L
            lat = (c - piv).dot(tang)
            c2 = c.copy()
            c2.z -= k * L * s * s
            c2.z += CUP * (lat * lat / L) * s
            new.append(c2)
        pitch = math.radians(rng.uniform(-PITCH, PITCH)); roll = math.radians(rng.uniform(-ROLL, ROLL))
        R = Matrix.Rotation(pitch, 4, tang) @ Matrix.Rotation(roll, 4, rad)
        for v, c in zip(me.vertices, new):
            v.co = piv + (R.to_3x3() @ (c - piv))
        fol_me.append(me)
    bark_me = [world_mesh(o) for o in bark_objs]
    fol_all = join_meshes([(m, 1) for m in fol_me], [bark_mat, fol_mat], "fol_all")
    bark_all = join_meshes([(m, 0) for m in bark_me], [bark_mat, fol_mat], "bark_all")
    pts = [v.co.copy() for v in fol_all.vertices]
    env = Envelope(pts, axis_xy(zmin + 0.5 * tree_h))
    bvh, proxy = env.proxy_bvh()
    lods = int(d["lods"]); fr = [1.0, 0.55, 0.30]; br = [1.0, 0.6, 0.4]
    result = []
    for i in range(lods):
        f = decimate(fol_all, fr[i], "f%d" % i); b = decimate(bark_all, br[i], "b%d" % i)
        me = join_meshes([(b, 0), (f, 1)], [bark_mat, fol_mat], "%s_LOD%d" % (d["species"], i))
        bake_normals_and_ao(me, env, bvh, tree_h)
        ob = bpy.data.objects.new("%s_LOD%d" % (d["species"], i), me)
        bpy.context.scene.collection.objects.link(ob)
        result.append(ob)
    bpy.data.objects.remove(proxy)
    for o in objs:
        bpy.data.objects.remove(o)
    return result


def pack_species(d):
    """Keep every object (topology, names, materials, billboards); rewrite normals + COLOR_0 on the real-geometry LODs."""
    res = []
    for o in [o for o in bpy.data.objects if o.type == 'MESH']:
        if len(o.data.polygons) <= 20 or len(o.material_slots) < 2:   # billboard quads and the like
            res.append(o)
            continue
        me = world_mesh(o)
        mats = [s.material for s in o.material_slots]
        # envelope from foliage verts only
        fol = set()
        for p in me.polygons:
            if not is_bark(mats[p.material_index] if p.material_index < len(mats) else None):
                fol.update(p.vertices)
        pts = [me.vertices[i].co.copy() for i in fol] or [v.co.copy() for v in me.vertices]
        zs = [v.co.z for v in me.vertices]
        near = [v.co for v in me.vertices if v.co.z < min(zs) + 0.05 * (max(zs) - min(zs))] or [Vector((0, 0, 0))]
        env = Envelope(pts, (sum(p.x for p in near) / len(near), sum(p.y for p in near) / len(near)))
        bvh, proxy = env.proxy_bvh()
        bake_normals_and_ao(me, env, bvh, max(zs) - min(zs))
        bpy.data.objects.remove(proxy)
        o.data = me
        o.matrix_world = Matrix.Identity(4)
        o.parent = None
        res.append(o)
    return res


def main():
    d = args()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=d["src"])
    out = card_species(d) if d["mode"] == "cards" else pack_species(d)
    for o in bpy.data.objects:
        o.select_set(o in out)
    bpy.context.view_layer.objects.active = out[0]
    kw = dict(filepath=d["out"], export_format='GLB', use_selection=True, export_apply=False, export_normals=True, export_texcoords=True)
    try:
        bpy.ops.export_scene.gltf(export_vertex_color='ACTIVE', **kw)
    except TypeError:
        bpy.ops.export_scene.gltf(**kw)
    print("## upgraded", d["src"], "->", d["out"], [(o.name, len(o.data.polygons)) for o in out])


main()
