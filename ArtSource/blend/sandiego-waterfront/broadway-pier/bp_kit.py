"""Shared helpers for the broadway-pier build (adapted from marina-park-south): materials, mesh accumulator, primitives, contour tracing, breakwater rock chunks."""
import sys, os, math, random
import bpy, bmesh, numpy as np
from mathutils import Vector, geometry
HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "textures")
GX = GY = None      # set by the build script (grid axes for contour())
class make_textures: TEX = TEX
_mats = {}
def mat(name, tex=None, rgb=None, rough=0.8, metal=0.0, emit=None):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(make_textures.TEX, tex + ".png"), check_existing=True)
        t.image.colorspace_settings.name = "sRGB"; t.interpolation = "Linear"
        nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    else:
        b.inputs["Base Color"].default_value = tuple((c / 255.0) ** 2.2 for c in rgb) + (1,)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if emit:
        b.inputs["Emission Color"].default_value = tuple((c / 255.0) ** 2.2 for c in emit[0]) + (1,); b.inputs["Emission Strength"].default_value = emit[1]
    _mats[name] = m; return m


# ---- mesh accumulator ----------------------------------------------------------------------------------------------------------------------
class M:
    def __init__(s, key): s.key = key; s.bm = bmesh.new(); s.uvl = s.bm.loops.layers.uv.new("UVMap")
    def face(s, pts, uvs, up=None):
        if up is not None:      # wind so the Newell normal points toward `up` (points and UVs reversed together)
            nx = ny = nz = 0.0
            for i in range(len(pts)):
                a, b = pts[i], pts[(i + 1) % len(pts)]
                nx += (a[1] - b[1]) * (a[2] + b[2]); ny += (a[2] - b[2]) * (a[0] + b[0]); nz += (a[0] - b[0]) * (a[1] + b[1])
            if nx * up[0] + ny * up[1] + nz * up[2] < 0: pts = pts[::-1]; uvs = uvs[::-1]
        vs = [s.bm.verts.new(p) for p in pts]
        try: f = s.bm.faces.new(vs)
        except ValueError:
            for v in vs: s.bm.verts.remove(v)
            return
        for l, uv in zip(f.loops, uvs): l[s.uvl].uv = uv
_meshes = {}
def MK(k):
    if k not in _meshes: _meshes[k] = M(k)
    return _meshes[k]
def Q(key, pts, uvs, up=None): MK(key).face(pts, uvs, up)

def box(key, cx, cy, yaw, hx, hy, z0, z1, tile=4.0, top=True, bottom=False):
    """Axis box rotated by yaw (radians), real-metre UVs."""
    c, s_ = math.cos(yaw), math.sin(yaw)
    P = [(cx + c * x - s_ * y, cy + s_ * x + c * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
    for i in range(4):
        a, b = P[i], P[(i + 1) % 4]; L = math.hypot(b[0] - a[0], b[1] - a[1]); nx, ny = (b[1] - a[1]) / L, -(b[0] - a[0]) / L
        Q(key, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], [(0, z0 / tile), (L / tile, z0 / tile), (L / tile, z1 / tile), (0, z1 / tile)], (nx, ny, 0))
    if top: Q(key, [(p[0], p[1], z1) for p in P], [(p[0] / tile, p[1] / tile) for p in P], (0, 0, 1))
    if bottom: Q(key, [(p[0], p[1], z0) for p in P], [(p[0] / tile, p[1] / tile) for p in P], (0, 0, -1))

def prism_n(key, cx, cy, r0, r1, z0, z1, n=8, tile=1.0, cap=True):
    for k in range(n):
        a0, a1 = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n; am = (a0 + a1) / 2
        Q(key, [(cx + r0 * math.cos(a0), cy + r0 * math.sin(a0), z0), (cx + r0 * math.cos(a1), cy + r0 * math.sin(a1), z0), (cx + r1 * math.cos(a1), cy + r1 * math.sin(a1), z1), (cx + r1 * math.cos(a0), cy + r1 * math.sin(a0), z1)],
          [(k / n, z0 / tile), ((k + 1) / n, z0 / tile), ((k + 1) / n, z1 / tile), (k / n, z1 / tile)], (math.cos(am), math.sin(am), 0))
    if cap: Q(key, [(cx + r1 * math.cos(2 * math.pi * k / n), cy + r1 * math.sin(2 * math.pi * k / n), z1) for k in range(n)], [(0.5 + 0.5 * math.cos(2 * math.pi * k / n), 0.5 + 0.5 * math.sin(2 * math.pi * k / n)) for k in range(n)], (0, 0, 1))

def hip_roof(key, cx, cy, yaw, hx, hy, z0, z1, over=0.4, tile=3.0):
    c, s_ = math.cos(yaw), math.sin(yaw)
    f = lambda x, y, z: (cx + c * x - s_ * y, cy + s_ * x + c * y, z)
    ex, ey = hx + over, hy + over; rx = max(hx - hy, 0.0)
    ring = [f(-ex, -ey, z0), f(ex, -ey, z0), f(ex, ey, z0), f(-ex, ey, z0)]; r0, r1 = f(-rx, 0, z1), f(rx, 0, z1)
    Q(key, [ring[0], ring[1], r1, r0], [(0, 0), (ex / tile, 0), (ex / tile, 1), (0, 1)], (s_, -c, 0.5))
    Q(key, [ring[2], ring[3], r0, r1], [(0, 0), (ex / tile, 0), (ex / tile, 1), (0, 1)], (-s_, c, 0.5))
    Q(key, [ring[1], ring[2], r1], [(0, 0), (1, 0), (0.5, 1)], (c, s_, 0.5)); Q(key, [ring[3], ring[0], r0], [(0, 0), (1, 0), (0.5, 1)], (-c, -s_, 0.5))

def rodq(key, a, b, hw, hh, up=(0, 0, 1)):
    """Square-section bar a->b (half width hw across horizontally, hh along `up`)."""
    d = Vector(b) - Vector(a); L = d.length
    if L < 1e-6: return
    d.normalize(); w = d.cross(Vector(up)); w = w.normalized() if w.length > 1e-6 else Vector((1, 0, 0)); h = w.cross(d).normalized()
    c4 = [(-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh)]
    ra = [Vector(a) + w * x + h * y for x, y in c4]; rb = [Vector(b) + w * x + h * y for x, y in c4]
    for i in range(4):
        j = (i + 1) % 4; mid = (ra[i] + ra[j]) / 2 - Vector(a)
        Q(key, [tuple(ra[i]), tuple(ra[j]), tuple(rb[j]), tuple(rb[i])], [(0, 0), (0.1, 0), (0.1, L), (0, L)], tuple(mid))
def contour(F, lv):
    """Marching squares loops (arrays of xy) at level lv over grid F (rows = GY, cols = GX)."""
    H_, W_ = F.shape; pts = {}; adj = {}
    def cross(k, a, b, pa, pb):
        if (a - lv) * (b - lv) < 0:
            t = (lv - a) / (b - a); pts[k] = (pa[0] + (pb[0] - pa[0]) * t, pa[1] + (pb[1] - pa[1]) * t); return True
        return False
    for j in range(H_ - 1):
        for i in range(W_ - 1):
            c = [F[j, i], F[j, i + 1], F[j + 1, i + 1], F[j + 1, i]]
            if all(v > lv for v in c) or all(v < lv for v in c): continue
            xy = [(GX[i], GY[j]), (GX[i + 1], GY[j]), (GX[i + 1], GY[j + 1]), (GX[i], GY[j + 1])]
            ks = [("h", i, j), ("v", i + 1, j), ("h", i, j + 1), ("v", i, j)]
            ed = []
            for e in range(4):
                a, b = e, (e + 1) % 4
                if ks[e] in pts or cross(ks[e], c[a], c[b], xy[a], xy[b]): ed.append(ks[e])
            if len(ed) == 2: segs = [(ed[0], ed[1])]
            elif len(ed) == 4: segs = [(ed[0], ed[1]), (ed[2], ed[3])]
            else: continue
            for p, q in segs: adj.setdefault(p, []).append(q); adj.setdefault(q, []).append(p)
    loops = []; seen = set()
    for k0 in adj:
        if k0 in seen: continue
        loop = [k0]; seen.add(k0); prev = None; cur = k0
        while True:
            nx = [n for n in adj[cur] if n != prev and n not in seen]
            if not nx: break
            prev, cur = cur, nx[0]; seen.add(cur); loop.append(cur)
        closed = len(loop) > 3 and k0 in adj[loop[-1]]
        loops.append((np.array([pts[k] for k in loop]), closed))
    return loops

def resample(P, step, closed):
    Q_ = np.vstack([P, P[:1]]) if closed else P
    d = np.hypot(*np.diff(Q_, axis=0).T); s = np.concatenate([[0], np.cumsum(d)]); n = max(2, int(s[-1] / step))
    t = np.linspace(0, s[-1], n + (0 if closed else 1), endpoint=not closed)
    return np.stack([np.interp(t, s, Q_[:, 0]), np.interp(t, s, Q_[:, 1])], 1), s[-1]

def smooth_pts(P, closed, passes=3):
    for _ in range(passes):
        if closed: P = (np.roll(P, 1, 0) + 2 * P + np.roll(P, -1, 0)) / 4
        else: P = np.vstack([P[:1], (P[:-2] + 2 * P[1:-1] + P[2:]) / 4, P[-1:]])
    return P

def hashf(a, b=0): x = (a * 73856093) ^ (b * 19349663); x = (x ^ (x >> 13)) * 1274126177 & 0xffffffff; return ((x ^ (x >> 16)) & 0xffff) / 65536.0
# ---- riprap: the library breakwater_coast.glb rock band, cut into chunks and laid along the shore -------------------------------------------
BW_FILE = r"C:\Users\Grant\Desktop\FoilLabUnity\ArtSource\VenueProps\breakwater_coast.glb"
BW_SC = 0.64            # game places it at 0.45 world scale = 0.64 of real metres (my asset is scaled 0.7)
def load_bw_chunks():
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=BW_FILE)
    new = [o for o in bpy.data.objects if o not in before]; ob = [o for o in new if o.type == "MESH"][0]
    mat_ = ob.data.materials[0]; mat_.name = "bw_rock"
    for im in bpy.data.images:
        if im.size[0] > 1024: im.scale(1024, 1024)
    me = ob.data; me.calc_loop_triangles(); uvd = me.uv_layers.active.data; mw = ob.matrix_world
    bins = {}
    for t in me.loop_triangles:
        ps = [mw @ me.vertices[v].co for v in t.vertices]; c = sum((p for p in ps), Vector()) / 3
        if c.y < 1.6: continue
        k = int((c.x + 48.2) // 4.0)
        if k < 2 or k > 20: continue
        bins.setdefault(k, []).append((ps, [tuple(uvd[l].uv) for l in t.loops]))
    chunks = []; dg = bpy.context.evaluated_depsgraph_get()
    for k in sorted(bins)[::2]:
        xc = -48.2 + k * 4.0 + 2.0; vs = {}; vl = []; fs = []; uvs = []
        for ps, uv in bins[k]:
            f = []
            for p in ps:
                key = (round(p.x, 3), round(p.y, 3), round(p.z, 3))
                if key not in vs: vs[key] = len(vl); vl.append((p.x - xc, p.y, p.z))
                f.append(vs[key])
            fs.append(f); uvs.append(uv)
        m = bpy.data.meshes.new("bwchunk"); m.from_pydata(vl, [], fs); u = m.uv_layers.new(name="UVMap")
        for pi, poly in enumerate(m.polygons):
            for li, l in enumerate(poly.loop_indices): u.data[l].uv = uvs[pi][li]
        o2 = bpy.data.objects.new("bwchunk", m); bpy.context.scene.collection.objects.link(o2)
        d = o2.modifiers.new("dec", "DECIMATE"); d.ratio = 0.2; d.use_collapse_triangulate = True
        bpy.context.view_layer.update(); ev = o2.evaluated_get(bpy.context.evaluated_depsgraph_get()); me2 = ev.to_mesh()
        uu = me2.uv_layers[0].data
        tris = [([tuple(me2.vertices[v].co) for v in p.vertices], [tuple(uu[l].uv) for l in p.loop_indices]) for p in me2.polygons]
        ev.to_mesh_clear(); bpy.data.objects.remove(o2, do_unlink=True); bpy.data.meshes.remove(m)
        chunks.append(tris)
    for o in new: bpy.data.objects.remove(o, do_unlink=True)
    print("bw chunks", len(chunks), "tris/chunk", [len(c) for c in chunks])
    return mat_, chunks
