"""Mesh/material kit for the cda-west build (runs inside Blender). Coordinates are pipeline-local metres (E, N, z up; z=0 is the lake)."""
import bpy, math, os
from mathutils import Vector, geometry

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "textures")
_mats = {}


def mat_tex(name, tex, rough=0.85, metal=0.0):
    """Principled material, base colour = an image texture (so it exports with real colour)."""
    key = "WEST_" + name
    if key in _mats: return _mats[key]
    m = bpy.data.materials.new(key); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage")
    p = os.path.join(TEX, tex + ".png")
    t.image = bpy.data.images.load(p, check_existing=True)
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    _mats[key] = m; return m


def mat_flat(name, rgb, rough=0.7, metal=0.0, emit=None):
    key = "WEST_" + name
    if key in _mats: return _mats[key]
    m = bpy.data.materials.new(key); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (rgb[0] / 255.0) ** 2.2, (rgb[1] / 255.0) ** 2.2, (rgb[2] / 255.0) ** 2.2, 1
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    m.diffuse_color = (rgb[0] / 255.0, rgb[1] / 255.0, rgb[2] / 255.0, 1)
    _mats[key] = m; return m


def glass(): return mat_flat("glass", (38, 58, 78), rough=0.06)
def trim(): return mat_flat("trim_white", (232, 230, 222), rough=0.6)
def trim_dark(): return mat_flat("trim_dark", (60, 62, 66), rough=0.6)
def door(): return mat_flat("door_wood", (92, 60, 42), rough=0.7)
def brickred(): return mat_tex("brick_red", "brick_red")
def pile(): return mat_flat("pile_wood", (74, 62, 52), rough=0.9)
def metal_dark(): return mat_flat("metal_dark", (50, 52, 56), rough=0.5, metal=0.6)


class Acc:
    """Accumulates faces (verts duplicated per face so UVs/flat shading are free) for one exported mesh object."""
    def __init__(s, name):
        s.name = name; s.mats = []; s.mi = {}; s.v = []; s.f = []; s.uv = []; s.fm = []

    def _m(s, m):
        if m.name not in s.mi: s.mi[m.name] = len(s.mats); s.mats.append(m)
        return s.mi[m.name]

    def face(s, pts, uvs, m):
        b = len(s.v); s.v.extend(pts); s.f.append(tuple(range(b, b + len(pts)))); s.uv.append(uvs); s.fm.append(s._m(m))

    def quad(s, a, b, c, d, m, uv=None):
        s.face([a, b, c, d], uv or [(0, 0), (1, 0), (1, 1), (0, 1)], m)

    def tri(s, a, b, c, m, uv=None):
        s.face([a, b, c], uv or [(0, 0), (1, 0), (0.5, 1)], m)

    def wallquad(s, A, B, z0, z1, m, tile=1.0, u0=0.0, vo=0.0):
        L = math.hypot(B[0] - A[0], B[1] - A[1])
        s.quad((A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1), m,
               [(u0 / tile, (z0 - vo) / tile), ((u0 + L) / tile, (z0 - vo) / tile), ((u0 + L) / tile, (z1 - vo) / tile), (u0 / tile, (z1 - vo) / tile)])

    def poly_flat(s, pts2, z, m, tile=2.0, up=True):
        """Tessellated horizontal polygon (concave ok)."""
        vs = [Vector((p[0], p[1], 0)) for p in pts2]
        tris = geometry.tessellate_polygon([vs])
        for t in tris:
            a, b, c = [pts2[i] for i in t]
            tri_pts = [(a[0], a[1], z), (b[0], b[1], z), (c[0], c[1], z)]
            n = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
            if (n > 0) != up: tri_pts = [tri_pts[0], tri_pts[2], tri_pts[1]]; a, b, c = a, c, b
            s.face(tri_pts, [(p[0] / tile, p[1] / tile) for p in (a, b, c)], m)

    def box(s, cx, cy, sx, sy, z0, z1, ang, mside, mtop=None, tile=1.0, bottom=False):
        """Oriented box, side faces + top (and optional bottom)."""
        ca, sa = math.cos(ang), math.sin(ang)
        hx, hy = sx / 2, sy / 2
        P = [(cx + ca * x - sa * y, cy + sa * x + ca * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
        for i in range(4): s.wallquad(P[i], P[(i + 1) % 4], z0, z1, mside, tile)
        if mtop is not False:
            m = mtop or mside
            s.quad((P[0][0], P[0][1], z1), (P[1][0], P[1][1], z1), (P[2][0], P[2][1], z1), (P[3][0], P[3][1], z1), m,
                   [(0, 0), (sx / tile, 0), (sx / tile, sy / tile), (0, sy / tile)])
        if bottom:
            s.quad((P[3][0], P[3][1], z0), (P[2][0], P[2][1], z0), (P[1][0], P[1][1], z0), (P[0][0], P[0][1], z0), mside)

    def cyl(s, cx, cy, r, z0, z1, m, n=6, cap=True, tile=1.0):
        pts = [(cx + r * math.cos(2 * math.pi * i / n), cy + r * math.sin(2 * math.pi * i / n)) for i in range(n)]
        for i in range(n):
            A, B = pts[i], pts[(i + 1) % n]
            s.quad((A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1), m, [(i / n, 0), ((i + 1) / n, 0), ((i + 1) / n, (z1 - z0) / tile), (i / n, (z1 - z0) / tile)])
        if cap: s.face([(p[0], p[1], z1) for p in pts], [(0.5 + 0.5 * math.cos(2 * math.pi * i / n), 0.5 + 0.5 * math.sin(2 * math.pi * i / n)) for i in range(n)], m)

    def build(s, coll):
        me = bpy.data.meshes.new(s.name)
        me.from_pydata(s.v, [], s.f)
        for m in s.mats: me.materials.append(m)
        uvl = me.uv_layers.new(name="UVMap")
        i = 0
        for p, uv in zip(me.polygons, s.uv):
            p.material_index = s.fm[p.index]
            for k in range(len(uv)): uvl.data[p.loop_start + k].uv = uv[k]
        me.update(); me.validate()
        ob = bpy.data.objects.new(s.name, me); coll.objects.link(ob)
        return ob


# ---- 2D polygon helpers --------------------------------------------------------------------------------------------------------
def area2(p): return 0.5 * sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p)))


def clean(poly, eps=0.25):
    """Drop duplicate / near-collinear vertices and make the ring counter-clockwise."""
    p = [tuple(q) for q in poly]
    if len(p) > 1 and p[0] == p[-1]: p = p[:-1]
    changed = True
    while changed and len(p) > 3:
        changed = False
        for i in range(len(p)):
            a, b, c = p[i - 1], p[i], p[(i + 1) % len(p)]
            ab = (b[0] - a[0], b[1] - a[1]); bc = (c[0] - b[0], c[1] - b[1])
            la = math.hypot(*ab); lb = math.hypot(*bc)
            if la < 0.15 or lb < 0.15 or abs(ab[0] * bc[1] - ab[1] * bc[0]) / max(la * lb, 1e-9) < 0.02 and ab[0] * bc[0] + ab[1] * bc[1] > 0:
                p.pop(i); changed = True; break
    if area2(p) < 0: p.reverse()
    return p


def offset(poly, o):
    """Miter offset of a CCW polygon outward by o (capped miter)."""
    n = len(poly); out = []
    for i in range(n):
        a, b, c = poly[i - 1], poly[i], poly[(i + 1) % n]
        d1 = (b[0] - a[0], b[1] - a[1]); d2 = (c[0] - b[0], c[1] - b[1])
        l1 = math.hypot(*d1) or 1; l2 = math.hypot(*d2) or 1
        n1 = (d1[1] / l1, -d1[0] / l1); n2 = (d2[1] / l2, -d2[0] / l2)
        bx, by = n1[0] + n2[0], n1[1] + n2[1]; bl = math.hypot(bx, by)
        if bl < 1e-6: out.append((b[0] + n1[0] * o, b[1] + n1[1] * o)); continue
        bx, by = bx / bl, by / bl
        k = min(1.0 / max(bx * n1[0] + by * n1[1], 0.5), 2.0)
        out.append((b[0] + bx * o * k, b[1] + by * o * k))
    return out


def obb(poly):
    """Min-area oriented rectangle: (cx, cy, ux, uy, L, W) with u the long axis."""
    best = None
    for i in range(len(poly)):
        a, b = poly[i], poly[(i + 1) % len(poly)]
        l = math.hypot(b[0] - a[0], b[1] - a[1])
        if l < 0.5: continue
        ux, uy = (b[0] - a[0]) / l, (b[1] - a[1]) / l; vx, vy = -uy, ux
        ps = [p[0] * ux + p[1] * uy for p in poly]; qs = [p[0] * vx + p[1] * vy for p in poly]
        L = max(ps) - min(ps); W = max(qs) - min(qs)
        if best is None or L * W < best[0]:
            cu = (max(ps) + min(ps)) / 2; cv = (max(qs) + min(qs)) / 2
            best = (L * W, ux, uy, vx, vy, L, W, cu, cv)
    _, ux, uy, vx, vy, L, W, cu, cv = best
    cx = cu * ux + cv * vx; cy = cu * uy + cv * vy
    if W > L: ux, uy, L, W = vx, vy, W, L
    return cx, cy, ux, uy, L, W
