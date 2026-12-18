"""18ft Skiff wings (racks): carbon tube racks, tramp mesh, lacing, footloops, chainplates.

Usage: blender -b <in.blend> -P edit_wings.py -- <out.blend>
Idempotent: deletes OWNED objects, rebuilds, saves. Frame: +X bow, +Y port, Z=0 waterline, metres.
Rack heights/positions are fitted by BVH raycasts against object `Hull` (deck edge smoothed, sampled every 0.1 m).

Grant's ruling (NOTES.md): each rack is ONE flat layer. Gunwale tube, outer rail, crossbars and forward diagonal
all lie in one plane; one net sheet; thin struts underneath to pads on the hull. No box, lattice, skirt or second
rail, so WingSkirt is no longer built (it is only deleted).

Photos behind the choices (Tools/BoatPipeline/workspace/18ft-skiff/refs):
  grant_rack_single_layer.png  single plane: heavy outer rail, net slung to the hull, few thin struts below.
  web/sb2022_IMG_0063.jpg      fat dark round outer rail, lashed diamond net, webbing loops standing on the rail,
                               struts going down to the hull side.
  web/sb2022_IMG_0104.jpg      carbon rail with moulded sleeve fittings, blue loops arching up from the rail,
                               net laced round the tubes with cord, diagonal strut to the hull.
  Andoo-charging...jpg         bow-on: rack plane rises outboard, aft crossbar vertical in plan, mesh visible.

Parts (all round tubing, class rule 2.135 m from CL, outer extent here 2.1195):
  gunwale tube 35 mm on rubber-soled brackets bolted to the deck edge; outer rail 50 mm tapering to 45 mm aft;
  crossbars 35/25 mm tapering; forward diagonal 35 mm; 4 struts 25 mm from rubber pads on the hull to clamp
  collars on the rail. Tees and corners are moulded sleeves/bosses. Tramp: 4 net bays, real thin sag, alpha-mesh
  texture + normal map (Mat_Tramp_Mesh), laced with helical cord (Mat_Rope) round every tube it touches.
"""
import json
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

OWNED = ("Wings", "WingTramps", "WingSkirt", "WingFootloops", "Chainplates")   # WingSkirt is deleted, never rebuilt

# ---- parameters (metres) ----
R_RAIL_F, R_RAIL_A = 0.0250, 0.0225      # outer rail 50 mm -> 45 mm
Y_OUT_F, Y_OUT_A = 2.0800, 2.0925        # rail centreline; aft boss 1.2*R keeps everything <= 2.1195
R_GUN = 0.0175                           # gunwale tube 35 mm
R_BAR, R_BAR_MID = 0.0175, 0.0125        # crossbars 35 mm (front, aft) / 25 mm (mid)
R_DIAG = 0.0175
R_STRUT = 0.0125
R_LACE = 0.0024                          # 4.8 mm lacing cord
X_FRONT, X_AFT = 0.28, -2.70             # front / aft crossbar stations (front crossbar also corner of the diagonal)
X_ROOT = 1.48                            # forward diagonal meets the gunwale here
X_MID = (-0.72, -1.71)
TOP_RISE_F, TOP_RISE_A = 0.0475, 0.0475     # rack = one flat plane: rail 0.02 above the gunwale tube centre
LIFT = 0.011                             # gunwale tube bottom above the deck (bracket height)
NET_SAG = 0.022
NET_TILE_M = 0.64                        # one texture tile = this many metres (16 diamonds, 4 cm each)
CHAINPLATE_Y = 0.884                     # 1.81 m apart
STRUT_X_RAIL = (0.00, -0.95, -1.80, -2.45)
STRUT_X_OFF = (0.20, 0.07, -0.07, -0.20)
LOOP_X = (-0.62, -1.12, -1.62, -2.12)    # footloop centres on the rail
SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
TEX_DIR = os.path.join(SCRIPT_DIR, "textures")
NET_BASE = "tex_18ft-skiff_tramp_mesh_basecolor.png"
NET_NORM = "tex_18ft-skiff_tramp_mesh_normal.png"
S_CARBON, S_STEEL, S_RUBBER, S_ROPE = 0, 1, 2, 3

TUBES = []     # registry for the free-end check: dict(name, pts, r, check)
BALLS = []
LACE_TRIS = [0]     # (centre, radius)


def args_out():
    a = sys.argv
    return a[a.index("--") + 1] if "--" in a else None


def lerp(a, b, t):
    return a + (b - a) * t


# ---------------------------------------------------------------- hull queries
class HullProbe:
    def __init__(self):
        h = bpy.data.objects["Hull"]
        dg = bpy.context.evaluated_depsgraph_get()
        self.bvh = BVHTree.FromObject(h, dg)
        self.cache = {}
        self.line = None

    def deck_edge(self, x):
        k = round(x, 3)
        if k in self.cache:
            return self.cache[k]
        res = None
        y = 1.6
        while y > 0.0:
            hit = self.bvh.ray_cast(Vector((x, y, 3.0)), Vector((0, 0, -1)), 6.0)
            if hit[0] is not None:
                res = (y, hit[0].z)
                break
            y -= 0.004
        res = res or (0.8, 0.40)
        self.cache[k] = res
        return res

    def build_line(self, x0, x1, step=0.1):
        n = int(round((x1 - x0) / step))
        xs = [x0 + (x1 - x0) * i / n for i in range(n + 1)]
        raw = [self.deck_edge(x) for x in xs]
        ys, zs = [r[0] for r in raw], [r[1] for r in raw]

        def smooth(a, passes=3):
            for _ in range(passes):
                a = [a[0]] + [(a[i - 1] + 2 * a[i] + a[i + 1]) / 4 for i in range(1, len(a) - 1)] + [a[-1]]
            return a
        self.line = (xs, smooth(ys, 4), smooth(zs, 4))

    def gunwale(self, x):
        xs, ys, zs = self.line
        x = min(max(x, xs[0]), xs[-1])
        f = (x - xs[0]) / (xs[1] - xs[0])
        i = min(int(f), len(xs) - 2)
        t = f - i
        return lerp(ys[i], ys[i + 1], t), lerp(zs[i], zs[i + 1], t)

    def knuckle_z(self, x, zmax):
        best, bz = -1.0, zmax - 0.2
        z = 0.0
        while z < zmax:
            hit = self.bvh.ray_cast(Vector((x, 3.0, z)), Vector((0, -1, 0)), 6.0)
            if hit[0] is not None and hit[0].y > best + 1e-4:
                best, bz = hit[0].y, z
            z += 0.01
        return bz

    def side_hit(self, x, z):
        hit = self.bvh.ray_cast(Vector((x, 3.0, z)), Vector((0, -1, 0)), 6.0)
        if hit[0] is None:
            return Vector((x, 0.7, z)), Vector((0, 1, 0))
        return hit[0], hit[1]

    def dist(self, p):
        r = self.bvh.find_nearest(p)
        return r[3] if r[0] is not None else 9.9


# ---------------------------------------------------------------- mesh builder
class Mesh:
    def __init__(self):
        self.v = []
        self.f = []          # (indices, uvs, slot)
        self.up = []         # face indices that must face +Z (open single-sided discs)

    def _ring_frames(self, pts, side_hint):
        n = len(pts)
        tans = []
        for i in range(n):
            a = pts[max(i - 1, 0)]
            b = pts[min(i + 1, n - 1)]
            tans.append((b - a).normalized())
        fr = []
        if side_hint is not None:
            for t in tans:
                v = side_hint - t * side_hint.dot(t)
                v.normalize()
                fr.append((v.cross(t).normalized(), v))
            return tans, fr
        t0 = tans[0]
        ref = Vector((0, 0, 1)) if abs(t0.z) < 0.95 else Vector((1, 0, 0))
        u = t0.cross(ref).normalized()
        for t in tans:
            u = (u - t * u.dot(t)).normalized()
            fr.append((u, t.cross(u).normalized()))
        return tans, fr

    def sweep(self, pts, radii, sides=12, slot=S_CARBON, caps=(True, True), closed=False, prof=None,
              side_hint=None, uv_scale=2.0, name=None, check=True):
        """Sweep a round (or `prof`) section along polyline pts; radii float, or per-point float/(ru, rv)."""
        pts = [Vector(p) for p in pts]
        if len(pts) < 2:
            return
        if not isinstance(radii, (list, tuple)):
            radii = [radii] * len(pts)
        radii = [(r, r) if not isinstance(r, (list, tuple)) else r for r in radii]
        tans, fr = self._ring_frames(pts, side_hint)
        if prof is None:
            prof = [(math.cos(2 * math.pi * k / sides), math.sin(2 * math.pi * k / sides)) for k in range(sides)]
        ns = len(prof)
        rings, arc, s = [], [], 0.0
        for i, p in enumerate(pts):
            if i:
                s += (p - pts[i - 1]).length
            arc.append(s)
            u, v = fr[i]
            ru, rv = radii[i]
            base = len(self.v)
            for a, b in prof:
                self.v.append(p + u * (a * ru) + v * (b * rv))
            rings.append(base)
        nseg = len(pts) if closed else len(pts) - 1
        for i in range(nseg):
            j = (i + 1) % len(pts)
            for k in range(ns):
                k2 = (k + 1) % ns
                idx = (rings[i] + k, rings[i] + k2, rings[j] + k2, rings[j] + k)
                a0 = arc[i] * uv_scale
                a1 = (arc[j] if j else arc[-1] + (pts[0] - pts[-1]).length) * uv_scale
                uv = ((a0, k / ns), (a0, (k + 1) / ns), (a1, (k + 1) / ns), (a1, k / ns))
                self.f.append((idx, uv, slot))
        if not closed:
            def cap(r0, rev):
                ids = [r0 + k for k in range(ns)]
                uvs = [(0.5 + 0.5 * prof[k][0] * 0.2, 0.5 + 0.5 * prof[k][1] * 0.2) for k in range(ns)]
                if rev:
                    ids.reverse()
                    uvs.reverse()
                self.f.append((tuple(ids), tuple(uvs), slot))
            if caps[0]:
                cap(rings[0], True)
            if caps[1]:
                cap(rings[-1], False)
        if name:
            TUBES.append({"name": name, "pts": pts, "r": max(max(r) for r in radii), "check": check})

    def lathe(self, a, d, profile, sides=12, slot=S_CARBON):
        """Surface of revolution about axis a + d*s; profile = [(s, radius), ...]. No end checks."""
        d = Vector(d).normalized()
        a = Vector(a)
        self.sweep([a + d * s for s, _ in profile], [r for _, r in profile], sides=sides, slot=slot, name=None)

    def ball(self, c, r, sides=10, rings=6, slot=S_CARBON):
        c = Vector(c)
        prof = []
        for i in range(rings + 1):
            ang = math.pi * i / rings
            prof.append((-math.cos(ang) * r, max(math.sin(ang) * r, r * 0.12)))
        self.lathe(c + Vector((0, 0, 0)) , (0, 0, 1), [(s + r, rad) for s, rad in prof], sides=sides, slot=slot)
        # lathe starts at c; shift so the ball is centred on c
        n = len(prof) * sides
        for i in range(len(self.v) - n, len(self.v)):
            self.v[i] = self.v[i] - Vector((0, 0, r))
        BALLS.append((c, r))

    def box(self, c, half, slot=S_CARBON, bevel=0.002, basis=None):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=2.0)
        for v in bm.verts:
            v.co.x *= half[0]
            v.co.y *= half[1]
            v.co.z *= half[2]
        if bevel > 0:
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect="EDGES")
        base = len(self.v)
        for v in bm.verts:
            p = Vector(v.co)
            if basis is not None:
                p = basis @ p
            self.v.append(Vector(c) + p)
        for f in bm.faces:
            ids = tuple(base + vv.index for vv in f.verts)
            uvs = tuple((self.v[i].x * 4, self.v[i].y * 4) for i in ids)
            self.f.append((ids, uvs, slot))
        bm.free()

    def disc(self, c, r, n=6, slot=S_STEEL):
        """Single-sided flat n-gon facing +Z (grommet face)."""
        base = len(self.v)
        for k in range(n):
            a = 2 * math.pi * k / n
            self.v.append(Vector(c) + Vector((math.cos(a) * r, math.sin(a) * r, 0.0)))
        self.up.append(len(self.f))
        self.f.append((tuple(range(base, base + n)), tuple((0.5 + 0.5 * math.cos(2 * math.pi * k / n), 0.5 + 0.5 * math.sin(2 * math.pi * k / n)) for k in range(n)), slot))

    def sheet(self, rows, uvrows, slot=0):
        """Open quad sheet from rows[i][j] with uv; collapsed edges become triangles."""
        idx = []
        for pr, ur in zip(rows, uvrows):
            idx.append([])
            for p in pr:
                self.v.append(Vector(p))
                idx[-1].append(len(self.v) - 1)
        for i in range(len(rows) - 1):
            for j in range(len(rows[0]) - 1):
                q = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                ids, uvs = [], []
                for (a, b) in q:
                    vi = idx[a][b]
                    if vi in ids or any((self.v[vi] - self.v[o]).length < 1e-6 for o in ids):
                        continue
                    ids.append(vi)
                    uvs.append(uvrows[a][b])
                if len(ids) >= 3:
                    n = (self.v[ids[1]] - self.v[ids[0]]).cross(self.v[ids[2]] - self.v[ids[0]])
                    if n.z < 0:
                        ids.reverse()
                        uvs.reverse()
                    self.f.append((tuple(ids), tuple(uvs), slot))

    def to_object(self, name, mats, collection, orient=True, sharp_deg=38):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(v) for v in self.v], [], [f[0] for f in self.f])
        me.update()
        uvl = me.uv_layers.new(name="UVMap")
        for poly, (ids, uvs, slot) in zip(me.polygons, self.f):
            poly.material_index = slot
            for li, uv in zip(poly.loop_indices, uvs):
                uvl.data[li].uv = uv
        for m in mats:
            me.materials.append(m)
        if orient:
            bm = bmesh.new()
            bm.from_mesh(me)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            bm.faces.ensure_lookup_table()
            for i in self.up:
                if bm.faces[i].normal.z < 0:
                    bm.faces[i].normal_flip()
            bm.to_mesh(me)
            bm.free()
        obj = bpy.data.objects.new(name, me)
        collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj
        for o in bpy.context.selected_objects:
            o.select_set(False)
        obj.select_set(True)
        try:
            bpy.ops.object.shade_smooth_by_angle(angle=math.radians(sharp_deg))
        except Exception as e:
            print("shade_smooth_by_angle failed", e)
            for p in me.polygons:
                p.use_smooth = True
        obj.select_set(False)
        return obj


# ---------------------------------------------------------------- helpers
def helix(mesh, p0, p1, R, pitch, rc, slot=S_ROPE, per_turn=7, phase=0.0, name=None, check=False):
    """Cord wound round the tube p0->p1 (tube radius R): lacing / lashing."""
    p0, p1 = Vector(p0), Vector(p1)
    ax = p1 - p0
    L = ax.length
    t = ax / L
    ref = Vector((0, 0, 1)) if abs(t.z) < 0.95 else Vector((1, 0, 0))
    u = t.cross(ref).normalized()
    v = t.cross(u).normalized()
    n = max(2, int(L / pitch * per_turn))
    pts = []
    for i in range(n + 1):
        s = L * i / n
        ang = 2 * math.pi * s / pitch + phase
        pts.append(p0 + t * s + (u * math.cos(ang) + v * math.sin(ang)) * (R + rc * 1.05))
    mesh.sweep(pts, rc, sides=4, slot=slot, name=name, check=check, uv_scale=8.0)


def chaikin(pts, it=2):
    pts = [Vector(p) for p in pts]
    for _ in range(it):
        out = [pts[0]]
        for a, b in zip(pts[:-1], pts[1:]):
            out += [a.lerp(b, 0.25), a.lerp(b, 0.75)]
        out.append(pts[-1])
        pts = out
    return pts


def poly_at(pts, cum, s_):
    s_ = min(max(s_, 0.0), cum[-1])
    i = 0
    while i < len(pts) - 2 and cum[i + 1] < s_:
        i += 1
    seg = pts[i + 1] - pts[i]
    f = (s_ - cum[i]) / max(seg.length, 1e-9)
    return pts[i] + seg * f, seg.normalized()


def lace_edge(mesh, pts, Rt, sides, pitch, per_turn, off, rc=0.0022):
    """ONE continuous round-cord spiral along the polyline pts (tube radius Rt). At each turn the cord leaves the
    tube through a grommet in the webbing hem on side sides[0] (and on sides[1] half a turn later, if given)."""
    cum = [0.0]
    for a, b in zip(pts[:-1], pts[1:]):
        cum.append(cum[-1] + (b - a).length)
    L = cum[-1]
    n = max(4, int(L / (pitch / per_turn)))
    nodes = []
    for k in range(n + 1):
        p, t = poly_at(pts, cum, L * k / n)
        u = (sides[0] - t * sides[0].dot(t)).normalized()
        v = t.cross(u).normalized()
        j = k % per_turn
        gj = [(0, sides[0])] + ([(per_turn // 2, sides[1])] if len(sides) > 1 else [])
        ang = 2 * math.pi * k / per_turn
        node = p + (u * math.cos(ang) + v * math.sin(ang)) * ((Rt + rc) / math.cos(math.pi / per_turn))
        for jg, sg_ in gj:
            d = min((j - jg) % per_turn, (jg - j) % per_turn)
            if d <= 3 and 0 < k < n:
                sd = (sg_ - t * sg_.dot(t)).normalized()
                g = p + sd * off + Vector((0, 0, 0.0025))
                if d == 0:
                    mesh.disc(g + Vector((0, 0, 0.0004)), 0.0048)
                    node = g
                else:
                    node = node.lerp(g, 0.6 * (1 - d / 4) ** 2)    # smooth dip towards the grommet
        nodes.append(node)
    f0 = len(mesh.f)
    mesh.sweep(nodes, rc, sides=5, slot=S_ROPE, uv_scale=8.0, name=None, check=False)
    LACE_TRIS[0] += sum(len(f[0]) - 2 for f in mesh.f[f0:])


def hem_strip(mesh, pts, inw, Rt, width, thick):
    """Flat webbing hem along a tube, beside it on the inboard side, lying in the rack plane."""
    off = Rt + 0.004 + width / 2
    path = [p + inw * off + Vector((0, 0, thick * 0.75)) for p in pts]
    mesh.sweep(path, [(thick / 2, width / 2)] * len(path), prof=[(1, -1), (1, 1), (-1, 1), (-1, -1)], side_hint=inw,
               slot=S_ROPE, uv_scale=3.0, name=None, check=False)


def tee(mesh, parent_pt, d, Rp, rc, slot=S_CARBON):
    """Moulded sleeve where a tube (axis d, radius rc) leaves a parent tube (radius Rp) at parent_pt."""
    prof = [(0.0, Rp * 1.00), (Rp * 1.0, Rp * 1.14), (Rp + 0.018, rc * 1.45),
            (Rp + 0.055, rc * 1.22), (Rp + 0.082, rc * 1.06), (Rp + 0.086, rc * 1.00)]
    mesh.lathe(parent_pt, d, prof, sides=12, slot=slot)


def collar(mesh, p, t, R, half=0.034):
    """Clamp collar around a tube of radius R at p, tube direction t."""
    prof = [(-half, R * 1.0), (-half + 0.004, R * 1.13), (half - 0.004, R * 1.13), (half, R * 1.0)]
    mesh.lathe(p - t * half, t, [(s + half, r) for s, r in prof], sides=14)


def bolt(mesh, p, n, r=0.0055, h=0.005):
    n = Vector(n).normalized()
    prof = [(0.0, r), (h * 0.7, r), (h, r * 0.8)]
    mesh.lathe(p, n, prof, sides=6, slot=S_STEEL)


# ---------------------------------------------------------------- textures / materials
def make_net_textures():
    import numpy as np
    bpath, npath = os.path.join(TEX_DIR, NET_BASE), os.path.join(TEX_DIR, NET_NORM)
    if os.path.exists(bpath) and os.path.exists(npath):
        return bpath, npath
    os.makedirs(TEX_DIR, exist_ok=True)
    n, P = 1024, 64.0                       # 16 diamonds per tile, 64 px along each axis diagonal
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    d1 = np.mod(x + y, P)
    d2 = np.mod(x - y, P)
    dist1 = np.minimum(d1, P - d1) / math.sqrt(2)    # perpendicular distance to nearest diagonal strand
    dist2 = np.minimum(d2, P - d2) / math.sqrt(2)
    w = 2.5                                          # strand half-width px (tile = 0.64 m -> 3.1 mm cord)
    h1 = np.sqrt(np.clip(1 - (dist1 / w) ** 2, 0, 1))
    h2 = np.sqrt(np.clip(1 - (dist2 / w) ** 2, 0, 1))
    # knots: thicker bumps where the two strand families cross
    kd = np.sqrt(dist1 ** 2 + dist2 ** 2)
    knot = np.clip(1 - (kd / 5.2) ** 2, 0, 1) ** 0.5
    height = np.maximum(np.maximum(h1, h2), knot * 1.25)
    on = np.maximum(h1, h2)
    alpha = np.clip(np.maximum(w - np.minimum(dist1, dist2), 0) / 1.2, 0, 1)
    alpha = np.maximum(alpha, np.clip((5.0 - kd) / 1.2, 0, 1))
    # twist striation along each strand
    tw1 = 0.5 + 0.5 * np.sin((x - y) * 0.9)
    tw2 = 0.5 + 0.5 * np.sin((x + y) * 0.9)
    grey = 0.035 + 0.02 * np.where(h1 > h2, tw1, tw2)
    img = np.zeros((n, n, 4), dtype=np.float32)
    img[..., 0] = grey
    img[..., 1] = grey
    img[..., 2] = grey * 1.05
    img[..., 3] = alpha
    # normal map from the strand height (OpenGL, +Y up); wrap = seamless
    hh = height * 0.9
    gx = (np.roll(hh, -1, 1) - np.roll(hh, 1, 1)) * 0.5
    gy = (np.roll(hh, -1, 0) - np.roll(hh, 1, 0)) * 0.5
    nrm = np.stack([-gx * 3.0, gy * 3.0, np.ones_like(gx)], -1)    # image row 0 is top: y gradient sign flips
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    nimg = np.ones((n, n, 4), dtype=np.float32)
    nimg[..., :3] = nrm * 0.5 + 0.5
    for arr, path, cs in ((img, bpath, "sRGB"), (nimg, npath, "Non-Color")):
        im = bpy.data.images.new("tmp_tex", n, n, alpha=True)
        im.pixels.foreach_set(np.flipud(arr).ravel())      # blender rows start at the bottom
        im.filepath_raw = path
        im.file_format = "PNG"
        im.save()
        bpy.data.images.remove(im)
    return bpath, npath


def fresh_mat(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    m.node_tree.nodes.clear()
    out = m.node_tree.nodes.new("ShaderNodeOutputMaterial")
    bsdf = m.node_tree.nodes.new("ShaderNodeBsdfPrincipled")
    m.node_tree.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return m, bsdf


def simple_mat(name, col, rough, metal=0.0):
    m, b = fresh_mat(name)
    b.inputs["Base Color"].default_value = (*col, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*col, 1)
    return m


def load_img(path, name, colorspace):
    for im in list(bpy.data.images):
        if im.name == name:
            bpy.data.images.remove(im)
    im = bpy.data.images.load(path)
    im.name = name
    im.colorspace_settings.name = colorspace
    return im


def setup_materials():
    carbon = simple_mat("Mat_Carbon_Twill", (0.03, 0.03, 0.035), 0.32, 0.0)
    steel = simple_mat("Mat_Stainless", (0.75, 0.76, 0.78), 0.28, 1.0)
    rope = simple_mat("Mat_Rope", (0.12, 0.35, 0.80), 0.7)
    rubber = simple_mat("Mat_Rubber", (0.02, 0.02, 0.02), 0.85)
    net, b = fresh_mat("Mat_Tramp_Mesh")
    nt = net.node_tree
    bpath, npath = make_net_textures()
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = load_img(bpath, NET_BASE, "sRGB")
    tex.interpolation = "Linear"
    ntex = nt.nodes.new("ShaderNodeTexImage")
    ntex.image = load_img(npath, NET_NORM, "Non-Color")
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 1.0
    nt.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], b.inputs["Normal"])
    rnd = nt.nodes.new("ShaderNodeMath")
    rnd.operation = "ROUND"                  # glTF exporter reads Round-on-alpha as alphaMode MASK
    nt.links.new(tex.outputs["Color"], b.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], rnd.inputs[0])
    nt.links.new(rnd.outputs["Value"], b.inputs["Alpha"])
    b.inputs["Roughness"].default_value = 0.75
    for attr, val in (("surface_render_method", "DITHERED"), ("blend_method", "CLIP")):
        try:
            setattr(net, attr, val)
        except Exception:
            pass
    net.use_backface_culling = False
    # orphans of the old skirt/footstrap materials
    for n in ("Mat_Wing_Skirt", "Mat_Wing_Mesh", "Mat_Footstrap"):
        m = bpy.data.materials.get(n)
        if m and m.users == 0:
            bpy.data.materials.remove(m)
    return carbon, steel, rubber, rope, net


# ---------------------------------------------------------------- main build
def build(probe, wings, net, foot, plates):
    probe.build_line(X_AFT - 0.2, X_ROOT + 0.2)
    TIPSPAN = X_FRONT - X_AFT

    for s in (1, -1):
        sfx = "R" if s > 0 else "L"
        zs_ = [probe.gunwale(X_AFT + (X_FRONT - X_AFT) * i / 12)[1] for i in range(13)]
        tilt = 0.5 * (zs_[-1] - zs_[0]) / (X_FRONT - X_AFT)          # half the sheer slope: keeps the tramp < 0.1 m thick
        zref = max(z + LIFT + R_GUN - tilt * (X_FRONT - X_AFT) * i / 12 for i, z in enumerate(zs_))
        zplane = lambda x: zref + tilt * (x - X_AFT)

        def S(p):
            return Vector((p[0], s * p[1], p[2]))

        def G(x):
            """gunwale tube centreline (on the deck edge, on the brackets): one near-level plane, brackets take up the sheer."""
            ye, zt = probe.gunwale(x)
            return S((x, ye - 0.030, max(zplane(x), zt + LIFT + R_GUN)))

        def tt(x):
            return min(max((X_FRONT - x) / TIPSPAN, 0.0), 1.0)

        def Rr(x):
            return lerp(R_RAIL_F, R_RAIL_A, tt(x))

        def RAIL(x):
            t = tt(x)
            return S((x, lerp(Y_OUT_F, Y_OUT_A, t), G(x).z + lerp(TOP_RISE_F, TOP_RISE_A, t) - (LIFT + R_GUN)))

        TF, TA = RAIL(X_FRONT), RAIL(X_AFT)
        GA, GR, GF = G(X_AFT), G(X_ROOT), G(X_FRONT)
        railxs = [X_FRONT, X_AFT]

        # -- gunwale tube (aft node -> root), balls at the corners
        gx = sorted(set([round(X_AFT + 0.2 * i, 3) for i in range(int((X_ROOT - X_AFT) / 0.2) + 1)] +
                       [X_FRONT, X_MID[0], X_MID[1], X_ROOT]), reverse=False)
        wings.sweep([G(x) for x in gx], R_GUN, sides=12, name=f"gunwale{sfx}")
        wings.ball(GA, R_GUN * 1.25)
        wings.ball(GR, R_GUN * 1.25)

        # -- outer rail, tapering, ends in corner bosses; forward diagonal; aft crossbar
        rail_pts = [RAIL(X_AFT + (X_FRONT - X_AFT) * i / 6) for i in range(7)]
        wings.sweep(rail_pts, [Rr(p.x) for p in rail_pts], sides=16, name=f"rail{sfx}")
        wings.ball(TF, R_RAIL_F * 1.22, sides=12, rings=7)
        wings.ball(TA, R_RAIL_A * 1.20, sides=12, rings=7)
        wings.sweep([TF, GR], [R_DIAG, R_DIAG * 0.94], sides=12, name=f"diag{sfx}")
        wings.sweep([GA, TA], [R_BAR, R_BAR * 0.94], sides=12, name=f"aftbar{sfx}")

        # -- front crossbar and two mid crossbars (tees at both ends, tapering outboard)
        wings.sweep([GF, TF], [R_BAR, R_BAR * 0.94], sides=12, name=f"frontbar{sfx}")
        tee(wings, GF, (TF - GF), R_GUN, R_BAR)
        for x in X_MID:
            a, b = G(x), RAIL(x)
            wings.sweep([a, b], [R_BAR_MID, R_BAR_MID * 0.92], sides=10, name=f"midbar{sfx}{x}")
            tee(wings, a, (b - a), R_GUN, R_BAR_MID)
            tee(wings, b, (a - b), Rr(x), R_BAR_MID * 0.92)
        # aft crossbar meets the gunwale in the corner ball; add a sleeve along the bar from the ball
        tee(wings, GA, (TA - GA), R_GUN * 1.0, R_BAR)

        # -- rubber-soled brackets under the gunwale tube
        for xb in (X_AFT + 0.10, X_MID[1], X_MID[0], X_FRONT, 0.88, X_ROOT - 0.05):
            ye, zt = probe.gunwale(xb)
            yc = ye - 0.030
            zc_tube = zt + LIFT + R_GUN
            top = zc_tube - 0.003
            bot = zt - 0.004
            c = S((xb, yc, (top + bot) / 2))
            wings.box(c, (0.040, 0.040, (top - bot) / 2), slot=S_CARBON, bevel=0.0035)
            wings.box(S((xb, yc, bot + 0.0015)), (0.044, 0.044, 0.0015), slot=S_RUBBER, bevel=0.0005)
            for dx in (-0.026, 0.026):
                for dy in (-0.029, 0.029):
                    bolt(wings, S((xb + dx, yc + dy, top)), (0, 0, 1))

        # -- struts: hull pads -> clamp collars on the rail (thin, in the plane's shadow under the net)
        for xr, off in zip(STRUT_X_RAIL, STRUT_X_OFF):
            Pr = RAIL(xr)
            xl = xr + off
            ye2, zt2 = probe.gunwale(xl)
            zl = min(probe.knuckle_z(xl, zt2) + 0.10, zt2 - 0.22)
            loc, nrm = probe.side_hit(xl, zl)
            nrm = Vector((nrm.x, nrm.y * s, nrm.z)).normalized()
            loc = S(loc)
            E = loc + nrm * 0.014
            d = (Pr - E).normalized()
            # pad: rubber sole, carbon plate, bolts, then the cup the strut plugs into
            wings.lathe(loc - nrm * 0.003, nrm, [(0.0, 0.040), (0.004, 0.040), (0.0045, 0.036), (0.0105, 0.036), (0.014, 0.0305)], sides=16, slot=S_RUBBER)
            tang = (nrm.cross(Vector((0, 0, 1)))).normalized()
            for sg in (-1, 1):
                bolt(wings, loc + nrm * 0.0115 + tang * 0.027 * sg, nrm, r=0.0045, h=0.004)
            wings.lathe(E - d * 0.004, d, [(0.0, 0.0245), (0.012, 0.0225), (0.030, R_STRUT * 1.5), (0.055, R_STRUT * 1.18), (0.064, R_STRUT * 1.04)], sides=12)
            wings.sweep([E, Pr], [R_STRUT, R_STRUT * 0.9], sides=10, name=f"strut{sfx}{xr}")
            # clamp collar on the rail + boss for the strut
            rt = (RAIL(xr - 0.1) - RAIL(xr + 0.1)).normalized()
            collar(wings, Pr, rt, Rr(xr))
            wings.lathe(Pr, -d, [(0.0, R_RAIL_A * 0.8), (0.012, R_STRUT * 1.9), (0.030, R_STRUT * 1.5), (0.052, R_STRUT * 1.15), (0.066, R_STRUT * 1.04)], sides=12)

        # -- tramp: 3 bays, each inset to a 25 mm webbing hem (grommets) running beside the tube it is laced to
        HEM_W, HEM_T = 0.025, 0.002
        nodes = [X_FRONT, X_MID[0], X_MID[1], X_AFT]
        node_r = {X_FRONT: R_BAR, X_AFT: R_BAR, X_MID[0]: R_BAR_MID, X_MID[1]: R_BAR_MID}
        NU, NV = 10, 8
        off_t = lambda Rt: Rt + 0.004 + 0.008              # grommets sit close to the tube edge of the hem
        ins = lambda Rt: Rt + 0.004 + HEM_W - 0.003          # net edge tucks 3 mm under the hem

        def across(x):
            d = RAIL(x) - G(x)
            d.z = 0
            return d.normalized()

        def bay(Af, Bf, n_u=NU, n_v=NV):
            rows, uvr = [], []
            for i in range(n_u + 1):
                u = i / n_u
                A, B = Af(u), Bf(u)
                w = (B - A).length
                row, ur = [], []
                for j in range(n_v + 1):
                    v = j / n_v
                    p = A.lerp(B, v)
                    p.z -= NET_SAG * math.sin(math.pi * u) * math.sin(math.pi * v)
                    row.append(p)
                    ur.append((A.x / NET_TILE_M, v * w / NET_TILE_M))
                rows.append(row)
                uvr.append(ur)
            net.sheet(rows, uvr, 0)

        def xline(xa, xb, n):
            return [lerp(xa, xb, i / n) for i in range(n + 1)]
        yo = Vector((0, s, 0))                                  # outboard
        for xa, xb in zip(nodes[:-1], nodes[1:]):
            xa2, xb2 = xa - ins(node_r[xa]) - 0.0, xb + ins(node_r[xb])
            bay(lambda u, xa2=xa2, xb2=xb2: G(lerp(xa2, xb2, u)) + across(lerp(xa2, xb2, u)) * ins(R_GUN),
                lambda u, xa2=xa2, xb2=xb2: RAIL(lerp(xa2, xb2, u)) - across(lerp(xa2, xb2, u)) * ins(Rr(lerp(xa2, xb2, u))))
            # hems + one continuous lacing spiral on each of the four edges of this bay
            ma = node_r[xa] + 0.030
            mb = node_r[xb] + 0.030
            ga, gb = xa - ma, xb + mb
            gp = [G(x) for x in xline(ga, gb, 6)]
            rp = [RAIL(x) for x in xline(ga, gb, 6)]
            hem_strip(wings, gp, yo, R_GUN, HEM_W, HEM_T)
            hem_strip(wings, rp, -yo, Rr(xa), HEM_W, HEM_T)
            lace_edge(wings, gp, R_GUN, [yo], 0.085, 12, off_t(R_GUN))
            lace_edge(wings, rp, Rr(xa), [-yo], 0.085, 12, off_t(Rr(xa)))
        # crossbars: hem on the net side(s), one spiral alternating through the two hems
        for x, hemsides in ((X_FRONT, (-1,)), (X_MID[0], (1, -1)), (X_MID[1], (1, -1)), (X_AFT, (1,))):
            a, b = G(x), RAIL(x)
            ax = (b - a).normalized()
            rr = node_r[x]
            pb = [a.lerp(b, f) for f in (0.0, 0.25, 0.5, 0.75, 1.0)]
            seg = [q for q in pb]
            seg[0] = a + ax * (R_GUN + 0.03)
            seg[-1] = b - ax * (Rr(x) + 0.03)
            seg = [seg[0].lerp(seg[-1], i / 4) for i in range(5)]
            xd = Vector((1, 0, 0))
            for sg in hemsides:
                hem_strip(wings, seg, xd * sg, rr, HEM_W, HEM_T)
            lace_edge(wings, seg, rr, [xd * h for h in hemsides], 0.18 if len(hemsides) > 1 else 0.10,
                      12, off_t(rr))

        # -- footloops: flat 45 mm webbing, slight slack, each foot a tab bar-tacked to a band wrapped once round the rail
        for xc in LOOP_X:
            c = RAIL(xc)
            R = Rr(xc)
            hl, H = 0.115, 0.085
            z0 = c.z + R + 0.0045
            ctrl = [Vector((xc - hl - 0.035, c.y, z0)), Vector((xc - hl, c.y, z0))]
            for q in range(1, 8):
                f = q / 8
                ctrl.append(Vector((xc - hl * math.cos(math.pi * f), c.y, z0 + H * math.sin(math.pi * f) ** 0.7 + 0.008 * math.sin(2 * math.pi * f))))
            ctrl += [Vector((xc + hl, c.y, z0)), Vector((xc + hl + 0.035, c.y, z0))]
            loop_pts = chaikin(ctrl, 1)
            foot.sweep(loop_pts, [(0.0015, 0.0225)] * len(loop_pts), prof=[(1, -1), (1, 1), (-1, 1), (-1, -1)],
                       side_hint=Vector((0, 1, 0)), slot=0, name=f"loop{sfx}{xc}", uv_scale=3.0)
            for sg in (-1, 1):
                fx = xc + sg * (hl + 0.012)
                foot.lathe(Vector((fx - 0.0225, c.y, c.z)), (1, 0, 0),
                           [(0.0, R + 0.0005), (0.001, R + 0.003), (0.044, R + 0.003), (0.045, R + 0.0005)], sides=16)
                foot.box(Vector((fx, c.y, z0 + 0.0015 + 0.0005)), (0.017, 0.0195, 0.0007), bevel=0.0003)

        # -- chainplate on the front crossbar, 0.905 m from CL
        a, b = GF, TF
        t = (CHAINPLATE_Y - abs(a.y)) / max(1e-6, abs(b.y) - abs(a.y))
        P = a.lerp(b, min(max(t, 0.0), 1.0))
        bd = (b - a).normalized()
        rc = lerp(R_BAR, R_BAR * 0.94, t)
        prof = [(0.0, rc), (0.004, rc * 1.12), (0.028, rc * 1.12), (0.032, rc)]
        plates.lathe(P - bd * 0.016, bd, prof, sides=14, slot=0)
        plates.box(P + Vector((0, -s * 0.0105, rc * 0.7 + 0.030)), (0.0035, 0.015, 0.034), slot=0, bevel=0.0018)
        pin_c = P + Vector((0, -s * 0.0105, rc * 0.7 + 0.044))
        plates.lathe(pin_c - Vector((0.012, 0, 0)), (1, 0, 0), [(0, 0.0085), (0.0015, 0.0085), (0.0015, 0.0045), (0.0225, 0.0045), (0.0225, 0.0085), (0.024, 0.0085)], sides=10, slot=0)
        TUBES.append({"name": f"cplate{sfx}", "pts": [P, P + Vector((0, 0, rc + 0.04))], "r": 0.004, "check": False})


def check_ends(probe):
    """Every tube end must land on another tube, a corner ball or the hull (pad)."""
    bad = []
    for t in TUBES:
        if not t["check"]:
            continue
        for end in (t["pts"][0], t["pts"][-1]):
            ok = False
            for o in TUBES:
                if o is t or o["name"] == t["name"]:
                    continue
                pts = o["pts"]
                for a, b in zip(pts[:-1], pts[1:]):
                    ab = b - a
                    L2 = ab.length_squared
                    f = 0.0 if L2 < 1e-12 else min(max((end - a).dot(ab) / L2, 0.0), 1.0)
                    if (end - (a + ab * f)).length <= o["r"] * 1.15 + 0.003:
                        ok = True
                        break
                if ok:
                    break
            if not ok:
                ok = any((end - c).length <= r + 0.002 for c, r in BALLS)
            if not ok:
                ok = probe.dist(end) <= 0.02
            if not ok:
                bad.append((t["name"], tuple(round(c, 3) for c in end)))
    n = sum(1 for t in TUBES if t["check"])
    print(f"@@TUBE ENDS checked {2 * n} ends on {n} tubes: {'PASS' if not bad else 'FAIL'} free={bad}")
    return bad


def main():
    out = args_out()
    TUBES.clear()
    BALLS.clear()
    for n in OWNED:
        o = bpy.data.objects.get(n)
        if o:
            me = o.data
            bpy.data.objects.remove(o, do_unlink=True)
            if me and me.users == 0:
                bpy.data.meshes.remove(me)

    exp = bpy.data.collections.get("EXPORT_HULL")
    wcol = bpy.data.collections.get("Wings")
    if wcol is None:
        wcol = bpy.data.collections.new("Wings")
    if exp is not None and wcol.name not in exp.children:
        exp.children.link(wcol)
    hcol = bpy.data.collections.get("Hardware") or wcol
    carbon, steel, rubber, rope, net_mat = setup_materials()

    probe = HullProbe()
    wings, net, foot, plates = Mesh(), Mesh(), Mesh(), Mesh()
    build(probe, wings, net, foot, plates)
    o1 = wings.to_object("Wings", [carbon, steel, rubber, rope], wcol)
    o2 = net.to_object("WingTramps", [net_mat], wcol, orient=False, sharp_deg=80)
    o5 = foot.to_object("WingFootloops", [rope], wcol)
    o3 = plates.to_object("Chainplates", [steel], hcol)
    objs = (o1, o2, o3, o5)
    tris = lambda o: sum(len(p.vertices) - 2 for p in o.data.polygons)
    ys = [abs(v.co.y) for o in objs for v in o.data.vertices]
    cps = [v.co.y for v in o3.data.vertices]
    print(f"WINGS tris Wings={tris(o1)} Tramps={tris(o2)} Footloops={tris(o5)} Chainplates={tris(o3)} total={sum(map(tris, objs))} "
          f"max|y|={max(ys):.4f} chainplate extent={max(cps)-min(cps):.3f}")
    print(f"@@LACING cord tris={LACE_TRIS[0]}")
    check_ends(probe)
    if out:
        bpy.ops.wm.save_as_mainfile(filepath=out)


main()
