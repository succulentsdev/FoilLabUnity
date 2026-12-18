"""Mesh kit for Seaport Village (runs inside Blender 5.x). Accumulates faces in a local frame (any nesting of rotate+translate frames),
box-projected / explicit UVs in real metres, image-textured Principled materials, bevel + smooth-by-angle on build."""
import bpy, bmesh, math, os, random
from mathutils import Vector, geometry

HERE = os.path.dirname(os.path.abspath(__file__))
TEXD = os.path.join(HERE, "textures")
_mats = {}


# ---- materials ----------------------------------------------------------------------------------------------------------------------------
def _img(name, nc=False):
    im = bpy.data.images.load(os.path.join(TEXD, name + ".png"), check_existing=True)
    im.colorspace_settings.name = "Non-Color" if nc else "sRGB"
    return im

def mtex(name, tex, rough=0.8, metal=0.0, nrm=True, alpha=False, strength=1.0, dbl=False):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = _img(tex)
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    if alpha:
        nt.links.new(t.outputs["Alpha"], b.inputs["Alpha"])
        try: m.surface_render_method = "DITHERED"
        except Exception: pass
        try: m.blend_method = "CLIP"; m.alpha_threshold = 0.5
        except Exception: pass
    if nrm and os.path.exists(os.path.join(TEXD, tex + "_n.png")):
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = _img(tex + "_n", True)
        nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = strength
        nt.links.new(n.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if dbl: m.use_backface_culling = False
    _mats[name] = m; return m

def mflat(name, rgb, rough=0.7, metal=0.0, emit=None):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = ((rgb[0] / 255.0) ** 2.2, (rgb[1] / 255.0) ** 2.2, (rgb[2] / 255.0) ** 2.2, 1)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    _mats[name] = m; return m


# ---- accumulator --------------------------------------------------------------------------------------------------------------------------
def _newell(p):
    n = [0.0, 0.0, 0.0]
    for i in range(len(p)):
        a, b = p[i], p[(i + 1) % len(p)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    return n

def _sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def _cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def _dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def _len(a): return math.sqrt(_dot(a, a))
def _norm(a):
    l = _len(a) or 1.0; return (a[0] / l, a[1] / l, a[2] / l)
def _mid(p): return tuple(sum(q[i] for q in p) / len(p) for i in range(3))


class Acc:
    def __init__(s, name, bevel=0.05, bevel_seg=2, smooth=True):
        s.name, s.bevel, s.bseg, s.smooth = name, bevel, bevel_seg, smooth
        s.mats, s.mi, s.faces = [], {}, []
        s.r, s.t, s.gz, s._st = 1 + 0j, 0j, 0.0, []

    # frames: local -> parent: p' = r * p + t, z' = z + dz
    def push(s, ang_deg, ox=0.0, oy=0.0, dz=0.0):
        s._st.append((s.r, s.t, s.gz))
        rn = complex(math.cos(math.radians(ang_deg)), math.sin(math.radians(ang_deg)))
        s.t = s.r * complex(ox, oy) + s.t; s.r = s.r * rn; s.gz += dz
    def pop(s): s.r, s.t, s.gz = s._st.pop()

    def _m(s, m):
        if m.name not in s.mi: s.mi[m.name] = len(s.mats); s.mats.append(m)
        return s.mi[m.name]

    def _w(s, p):
        w = s.r * complex(p[0], p[1]) + s.t; return (w.real, w.imag, p[2] + s.gz)

    def poly(s, pts, mat, uvs=None, hint=None, tile=2.0, uvoff=(0.0, 0.0)):
        """Convex planar polygon in the local frame. hint = a vector (local) the face should look along; uvs default to box projection / tile."""
        pts = [tuple(p) for p in pts]
        if len(pts) < 3: return
        n = _newell(pts)
        if hint is not None and _dot(n, hint) < 0:
            pts.reverse(); n = [-c for c in n]; uvs = uvs[::-1] if uvs else None
        if _len(n) < 1e-9: return
        if uvs is None:
            ax = max(range(3), key=lambda i: abs(n[i]))
            f = ((lambda p: (p[0], p[1])) if ax == 2 else (lambda p: (p[0], p[2])) if ax == 1 else (lambda p: (p[1], p[2])))
            uvs = [((f(p)[0] / tile) + uvoff[0], (f(p)[1] / tile) + uvoff[1]) for p in pts]
        s.faces.append(([s._w(p) for p in pts], uvs, s._m(mat)))

    def quad(s, a, b, c, d, mat, **k): s.poly([a, b, c, d], mat, **k)

    def tess(s, outer, holes, to3, mat, hint, uv=None):
        """Polygon with holes: 2D loops (outer, [holes]); to3 maps (u, v) -> local 3D; uv maps (u, v) -> uv (default (u, v) / 2)."""
        loops = [outer] + list(holes); vs = [[Vector((p[0], p[1], 0)) for p in lp] for lp in loops]
        flat = [p for lp in loops for p in lp]
        for tri in geometry.tessellate_polygon(vs):
            pts2 = [flat[i] for i in tri]
            s.poly([to3(*p) for p in pts2], mat, uvs=[(uv(*p) if uv else (p[0] / 2, p[1] / 2)) for p in pts2], hint=hint)

    # ---- solids ----
    def box(s, x0, x1, y0, y1, z0, z1, mat, top=True, bottom=False, tile=2.0, sides=(1, 1, 1, 1), uvoff=(0, 0)):
        c = [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
        for i in range(4):
            if not sides[i]: continue
            a, b = c[i], c[(i + 1) % 4]; s.poly([(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], mat, tile=tile, uvoff=uvoff)
        if top: s.poly([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], mat, tile=tile, uvoff=uvoff)
        if bottom: s.poly([(x0, y1, z0), (x1, y1, z0), (x1, y0, z0), (x0, y0, z0)], mat, tile=tile)

    def obox(s, cx, cy, ang, hx, hy, z0, z1, mat, top=True, bottom=False, tile=2.0):
        ca, sa = math.cos(ang), math.sin(ang)
        P = [(cx + ca * x - sa * y, cy + sa * x + ca * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
        for i in range(4):
            a, b = P[i], P[(i + 1) % 4]; s.poly([(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], mat, tile=tile)
        if top: s.poly([(p[0], p[1], z1) for p in P], mat, tile=tile)
        if bottom: s.poly([(p[0], p[1], z0) for p in P[::-1]], mat, tile=tile)

    def beam(s, a, b, w, h, mat, tile=2.0, ends=True):
        """Rectangular bar from a to b, w wide (horizontal-ish side) x h thick."""
        d = _sub(b, a); L = _len(d)
        if L < 1e-6: return
        d = _norm(d); up = (0.0, 0.0, 1.0) if abs(d[2]) < 0.95 else (1.0, 0.0, 0.0)
        sd = _norm(_cross(d, up)); u = _cross(sd, d)
        def C(p, i, j): return tuple(p[k] + sd[k] * w / 2 * i + u[k] * h / 2 * j for k in range(3))
        A = [C(a, -1, -1), C(a, 1, -1), C(a, 1, 1), C(a, -1, 1)]; B = [C(b, -1, -1), C(b, 1, -1), C(b, 1, 1), C(b, -1, 1)]
        mid = _mid(A + B)
        for i in range(4):
            q = [A[i], A[(i + 1) % 4], B[(i + 1) % 4], B[i]]; s.poly(q, mat, tile=tile, hint=_sub(_mid(q), mid))
        if ends:
            s.poly(A, mat, tile=tile, hint=_sub(_mid(A), mid)); s.poly(B, mat, tile=tile, hint=_sub(_mid(B), mid))

    def cyl(s, cx, cy, r, z0, z1, mat, n=8, cap=True, r1=None, tile=2.0, rot=0.0, uvmeters=True):
        r1 = r if r1 is None else r1
        for i in range(n):
            a0, a1 = rot + 2 * math.pi * i / n, rot + 2 * math.pi * (i + 1) / n
            p = [(cx + r * math.cos(a0), cy + r * math.sin(a0), z0), (cx + r * math.cos(a1), cy + r * math.sin(a1), z0),
                 (cx + r1 * math.cos(a1), cy + r1 * math.sin(a1), z1), (cx + r1 * math.cos(a0), cy + r1 * math.sin(a0), z1)]
            circ = 2 * math.pi * r / n
            s.poly(p, mat, uvs=[(i * circ / tile, z0 / tile), ((i + 1) * circ / tile, z0 / tile), ((i + 1) * circ / tile, z1 / tile), (i * circ / tile, z1 / tile)],
                   hint=(math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2), 0))
        if cap and r1 > 0.001: s.poly([(cx + r1 * math.cos(rot + 2 * math.pi * i / n), cy + r1 * math.sin(rot + 2 * math.pi * i / n), z1) for i in range(n)], mat, hint=(0, 0, 1), tile=tile)

    def pyramid(s, ring, z0, apex, mat, uvtile=2.0):
        """Roof pyramid / cone over a ring with an apex (x, y, z); UVs follow the slope (u along the eave, v up the slope)."""
        cx = sum(p[0] for p in ring) / len(ring); cy = sum(p[1] for p in ring) / len(ring)
        for i in range(len(ring)):
            a, b = ring[i], ring[(i + 1) % len(ring)]
            s.slope([(a[0], a[1], z0), (b[0], b[1], z0), apex], mat, hint=((a[0] + b[0]) / 2 - cx, (a[1] + b[1]) / 2 - cy, 0.0), tile=uvtile)

    def slope(s, pts, mat, hint, tile=2.0):
        """Roof slope polygon, eave edge first (pts[0]->pts[1]): u along the eave, v up the slope surface (metres / tile)."""
        p0 = pts[0]; e = _norm(_sub(pts[1], pts[0]))
        n = _norm(_newell(pts));
        if _dot(n, hint) < 0: n = (-n[0], -n[1], -n[2])
        v = _norm(_cross(n, e)); v = v if v[2] >= 0 else (-v[0], -v[1], -v[2])
        s.poly(pts, mat, uvs=[(_dot(_sub(p, p0), e) / tile, _dot(_sub(p, p0), v) / tile) for p in pts], hint=hint)

    def prism(s, ring, z0, z1, mat, top=True, tile=2.0, bottom=False):
        """Extruded ring (any simple polygon, CCW outward walls); walls UV (along edge, z)."""
        ring = ccw(ring); u = 0.0
        for i in range(len(ring)):
            a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1]); n = (b[1] - a[1], -(b[0] - a[0]), 0)
            s.poly([(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], mat, hint=n,
                   uvs=[(u / tile, z0 / tile), ((u + L) / tile, z0 / tile), ((u + L) / tile, z1 / tile), (u / tile, z1 / tile)]); u += L
        if top: s.tess(ring, [], lambda x, y: (x, y, z1), mat, (0, 0, 1), uv=lambda x, y: (x / tile, y / tile))
        if bottom: s.tess(ring, [], lambda x, y: (x, y, z0), mat, (0, 0, -1), uv=lambda x, y: (x / tile, y / tile))

    # ---- build ----
    def build(s, coll):
        me = bpy.data.meshes.new(s.name)
        verts, fcs, uvs, mi = [], [], [], []
        for pts, uv, m in s.faces:
            b = len(verts); verts.extend(pts); fcs.append(tuple(range(b, b + len(pts)))); uvs.append(uv); mi.append(m)
        me.from_pydata(verts, [], fcs)
        for m in s.mats: me.materials.append(m)
        uvl = me.uv_layers.new(name="UVMap")
        for p in me.polygons:
            p.material_index = mi[p.index]
            for k in range(p.loop_total if hasattr(p, "loop_total") else len(p.vertices)): uvl.data[p.loop_start + k].uv = uvs[p.index][k]
        me.update()
        bm = bmesh.new(); bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
        bm.to_mesh(me); bm.free(); me.update()
        ob = bpy.data.objects.new(s.name, me); coll.objects.link(ob)
        if s.bevel > 0:
            bpy.context.view_layer.objects.active = ob
            md = ob.modifiers.new("Bevel", "BEVEL"); md.width = s.bevel; md.segments = s.bseg; md.limit_method = "ANGLE"; md.angle_limit = math.radians(35)
            md.use_clamp_overlap = True
            bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True)
            bpy.ops.object.modifier_apply(modifier="Bevel")
        if s.smooth:
            bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob
            try: bpy.ops.object.shade_smooth_by_angle(angle=math.radians(40))
            except Exception as e: print("smooth fail", e)
        return ob


# ---- 2D helpers -----------------------------------------------------------------------------------------------------------------------------
def area2(p): return 0.5 * sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p)))
def ccw(p):
    p = [tuple(q) for q in p]; return p if area2(p) >= 0 else p[::-1]
def rect_ring(x0, x1, y0, y1): return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
def ngon(cx, cy, r, n, rot=0.0): return [(cx + r * math.cos(rot + 2 * math.pi * i / n), cy + r * math.sin(rot + 2 * math.pi * i / n)) for i in range(n)]


class WF:
    """Wall frame on edge A->B of a CCW ring: u along the edge, z up, o along the outward normal."""
    def __init__(s, A, B):
        s.A, s.B = A, B; s.L = math.hypot(B[0] - A[0], B[1] - A[1]); s.t = ((B[0] - A[0]) / s.L, (B[1] - A[1]) / s.L); s.n = (s.t[1], -s.t[0])
    def P(s, u, z, o=0.0): return (s.A[0] + s.t[0] * u + s.n[0] * o, s.A[1] + s.t[1] * u + s.n[1] * o, z)
    def n3(s): return (s.n[0], s.n[1], 0.0)
    def box(s, a, u0, u1, z0, z1, o0, o1, mat, top=True, bottom=False):
        """Box between u0..u1, z0..z1, outward offsets o0..o1 (o1 > o0 is further out of the wall)."""
        P = s.P
        c = [(u0, o0), (u1, o0), (u1, o1), (u0, o1)]
        # faces: front (o1), back skipped, left/right, top, bottom
        a.poly([P(u0, z0, o1), P(u1, z0, o1), P(u1, z1, o1), P(u0, z1, o1)], mat, hint=s.n3())
        a.poly([P(u0, z0, o0), P(u0, z0, o1), P(u0, z1, o1), P(u0, z1, o0)], mat, hint=(-s.t[0], -s.t[1], 0))
        a.poly([P(u1, z0, o1), P(u1, z0, o0), P(u1, z1, o0), P(u1, z1, o1)], mat, hint=(s.t[0], s.t[1], 0))
        if top: a.poly([P(u0, z1, o1), P(u1, z1, o1), P(u1, z1, o0), P(u0, z1, o0)], mat, hint=(0, 0, 1))
        if bottom: a.poly([P(u0, z0, o0), P(u1, z0, o0), P(u1, z0, o1), P(u0, z0, o1)], mat, hint=(0, 0, -1))


def hole_rect(u0, u1, z0, z1, depth=0.3, back=None, rev=None):
    return dict(pts=[(u0, z0), (u1, z0), (u1, z1), (u0, z1)], depth=depth, back=back, rev=rev)

def hole_arch(u0, u1, z0, z1, rise, depth=0.4, back=None, rev=None, n=8):
    """Rectangle with a semicircular-ish (segmental) arched head: the arch springs at z1 - rise."""
    zs = z1 - rise; cu = (u0 + u1) / 2; w = (u1 - u0) / 2
    arc = [(cu + w * math.cos(math.pi * j / n), zs + rise * math.sin(math.pi * j / n)) for j in range(1, n)]
    return dict(pts=[(u0, z0), (u1, z0), (u1, zs)] + arc + [(u0, zs)], depth=depth, back=back, rev=rev)


def wall(a, W, z0, z1, mat, holes=(), tile=2.0, uoff=0.0, rev_mat=None):
    """The outer face of wall frame W from z0 to z1 with holes (see hole_*): reveals (rev_mat or mat) go in by the hole depth, the back is a pane."""
    uvf = lambda u, z: (u / tile + uoff, z / tile)
    outer = [(0, z0), (W.L, z0), (W.L, z1), (0, z1)]
    a.tess(outer, [h["pts"] for h in holes], lambda u, z: W.P(u, z), mat, W.n3(), uv=uvf)
    for h in holes:
        pts, d = h["pts"], h["depth"]; cu = sum(p[0] for p in pts) / len(pts); cz = sum(p[1] for p in pts) / len(pts)
        rm = h["rev"] or rev_mat or mat
        for i in range(len(pts)):
            p, q = pts[i], pts[(i + 1) % len(pts)]
            if math.hypot(q[0] - p[0], q[1] - p[1]) < 1e-5: continue
            quad = [W.P(p[0], p[1], 0), W.P(q[0], q[1], 0), W.P(q[0], q[1], -d), W.P(p[0], p[1], -d)]
            mid = ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2)
            a.poly(quad, rm, hint=_sub(W.P(cu, cz, -d / 2), W.P(mid[0], mid[1], -d / 2)), uvs=[(0, 0), (0.2, 0), (0.2, d / 2), (0, d / 2)] if False else None)
        if h["back"] is not None:
            a.tess(pts, [], lambda u, z: W.P(u, z, -d), h["back"], W.n3(), uv=lambda u, z: (u / 3.0, z / 3.0))
