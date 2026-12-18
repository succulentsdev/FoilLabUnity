"""18ft Skiff hull and cockpit detail pass (idempotent). Adds detail ON the signed-off Hull; never edits Hull.

blender -b <in.blend> -P edit_hull_detail.py -- <out.blend>

Run after edit_hull.py (and normally after edit_appendages.py so CaseTrunk is present; it falls back to constants).
Owns the objects in OWNED. Heights come from BVH raycasts onto `Hull` (and CockpitFittings for tank tops),
so everything re-fits if the hull changes. Nothing here moves the hull outline: parts sit on the deck/transom
within a few mm. Frame: +X bow, +Y port, +Z up, Z=0 waterline, 1 unit = 1 m.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

OWNED = ("Hull_Nonskid", "Hull_Bulkheads", "Hull_Case_Top", "Hull_Step_Partners", "Hull_Chainplate_Pads",
         "Hull_Deck_Hardware", "Hull_Transom_Details", "Hull_Bow_Fitting")
MATS = {  # name: (viewport/base colour, metallic, roughness)
    "Mat_Gelcoat_White": ((0.88, 0.88, 0.86, 1), 0.0, 0.25),
    "Mat_Nonskid": ((0.30, 0.31, 0.32, 1), 0.0, 0.9),
    "Mat_Carbon_Twill": ((0.05, 0.05, 0.055, 1), 0.2, 0.35),
    "Mat_Stainless": ((0.72, 0.73, 0.75, 1), 1.0, 0.3),
    "Mat_Rope": ((0.85, 0.80, 0.62, 1), 0.0, 0.85),
    "Mat_Rubber": ((0.03, 0.03, 0.03, 1), 0.0, 0.8),
}
BEVEL = 0.002

hull = None
bvh_hull = None
bvh_tank = None


def get_mat(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    col, met, rough = MATS[name]
    m.diffuse_color = col
    try:
        m.use_nodes = True
        b = m.node_tree.nodes.get("Principled BSDF")
        if b:
            b.inputs["Base Color"].default_value = col
            b.inputs["Metallic"].default_value = met
            b.inputs["Roughness"].default_value = rough
    except Exception:
        pass
    return m


# ------------------------------------------------------------------ hull queries
def dz(x, y, tank=False):
    """Highest hull (optionally tank) surface z at (x,y), by a downward ray; None when off the deck."""
    o = Vector((x, y, 2.0))
    d = Vector((0, 0, -1))
    best = None
    for bv, ok in ((bvh_tank, tank), (bvh_hull, True)):
        if bv is None or not ok:
            continue
        r = bv.ray_cast(o, d)
        if r[0] is not None:
            best = r[0].z
            break
    return best


_YG = {}


def yg(x):
    """Gunwale half-breadth at x: outermost y that still has a deck hit (1 mm bisection)."""
    k = round(x, 3)
    if k not in _YG:
        lo, hi = 0.2, 1.0
        for _ in range(12):
            mid = (lo + hi) / 2
            if bvh_hull.ray_cast(Vector((x, mid, 2)), Vector((0, 0, -1)))[0] is not None:
                lo = mid
            else:
                hi = mid
        _YG[k] = lo
    return _YG[k]


def transom_hit(y, z):
    r = bvh_hull.ray_cast(Vector((-4.0, y, z)), Vector((1, 0, 0)))
    return r[0], r[1]


def stem_hit(z):
    r = bvh_hull.ray_cast(Vector((4.5, 0.0, z)), Vector((-1, 0, 0)))
    return r[0], r[1]


# ------------------------------------------------------------------ geometry kit
class B:
    def __init__(self, name, mats):
        self.name = name
        self.mats = list(mats)
        self.bm = bmesh.new()

    def mi(self, m):
        return self.mats.index(m)

    def face(self, vs, mat):
        try:
            f = self.bm.faces.new(vs)
        except ValueError:
            return None
        f.material_index = self.mi(mat)
        return f

    def V(self, p):
        return self.bm.verts.new(tuple(p))

    def ring_loft(self, rings, mat, cap0=True, cap1=True, closed=True):
        """rings: list of vert lists (same length). Builds the skin and caps."""
        n = len(rings[0])
        for a, b in zip(rings, rings[1:]):
            for j in range(n):
                jn = (j + 1) % n
                if not closed and jn == 0:
                    continue
                self.face((a[j], a[jn], b[jn], b[j]), mat)
        if cap0:
            self.face(rings[0][::-1], mat)
        if cap1:
            self.face(rings[-1], mat)

    def prism(self, outline, z0, z1, mat):
        """Vertical prism from an xy outline (CCW)."""
        r0 = [self.V((x, y, z0)) for x, y in outline]
        r1 = [self.V((x, y, z1)) for x, y in outline]
        self.ring_loft([r0, r1], mat)

    def obox(self, c, ex, ey, ez, sx, sy, sz, mat):
        c, ex, ey, ez = map(Vector, (c, ex, ey, ez))
        vs = {}
        for i in (-1, 1):
            for j in (-1, 1):
                for k in (-1, 1):
                    vs[(i, j, k)] = self.V(c + ex * (i * sx / 2) + ey * (j * sy / 2) + ez * (k * sz / 2))
        for ax, sgn in ((0, 1), (0, -1), (1, 1), (1, -1), (2, 1), (2, -1)):
            quad = []
            others = [a for a in range(3) if a != ax]
            for (p, q) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                key = [0, 0, 0]
                key[ax] = sgn
                key[others[0]] = p
                key[others[1]] = q
                quad.append(vs[tuple(key)])
            f = self.face(quad, mat)
            if f is not None:
                pass
        # orientation fixed globally by recalc_face_normals at the end

    def axis_ring(self, p, a, u, v, r, n, rx=None):
        return [self.V(Vector(p) + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * r) for i in range(n)]

    def cyl(self, p0, p1, r, n, mat, r1=None):
        p0, p1 = Vector(p0), Vector(p1)
        a = (p1 - p0).normalized()
        u = a.cross(Vector((0, 0, 1)) if abs(a.z) < 0.9 else Vector((1, 0, 0))).normalized()
        v = a.cross(u)
        self.ring_loft([self.axis_ring(p0, a, u, v, r, n), self.axis_ring(p1, a, u, v, r if r1 is None else r1, n)], mat)

    def torus(self, c, axis, R, r, nR, nr, mat):
        c, a = Vector(c), Vector(axis).normalized()
        u = a.cross(Vector((0, 0, 1)) if abs(a.z) < 0.9 else Vector((1, 0, 0))).normalized()
        v = a.cross(u)
        rings = []
        for i in range(nR):
            t = 2 * math.pi * i / nR
            rad = u * math.cos(t) + v * math.sin(t)
            cen = c + rad * R
            rings.append([self.V(cen + rad * (r * math.cos(2 * math.pi * j / nr)) + a * (r * math.sin(2 * math.pi * j / nr))) for j in range(nr)])
        n = nR
        for i in range(n):
            a_, b_ = rings[i], rings[(i + 1) % n]
            for j in range(nr):
                jn = (j + 1) % nr
                self.face((a_[j], a_[jn], b_[jn], b_[j]), mat)

    def eye(self, x, y, base_top, axis, R, r, mat="Mat_Stainless"):
        """Standing eye: short post from the base plate top up into a torus whose plane contains the lead.
        axis = ring normal (the line passes through the hole along this axis)."""
        zc = base_top + 0.004 + R + r
        self.cyl((x, y, base_top - 0.001), (x, y, zc - R), 0.0045, 10, mat)
        self.torus((x, y, zc), axis, R, r, 16, 6, mat)
        return zc

    def ellipse_ring(self, cx, cy, ax, by, z, n=28):
        return [self.V((cx + ax * math.cos(2 * math.pi * i / n), cy + by * math.sin(2 * math.pi * i / n), z)) for i in range(n)]

    def finish(self):
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_area() < 1e-10], context="FACES_ONLY")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        # per-island outward check (closed shells only): flip islands with negative signed volume
        # (recalc handles closed shells; open skins are made outward by construction + recalc)
        bm.normal_update()
        hard = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(35)]
        if hard:
            bmesh.ops.bevel(bm, geom=hard, offset=BEVEL, segments=2, profile=0.5, affect="EDGES")
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], quad_method="BEAUTY", ngon_method="BEAUTY")
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_area() < 1e-10], context="FACES_ONLY")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        uv = bm.loops.layers.uv.verify()
        for f in bm.faces:
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for lp in f.loops:
                p = lp.vert.co
                lp[uv].uv = {0: (p.y, p.z), 1: (p.x, p.z), 2: (p.x, p.y)}[ax]
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me)
        bm.free()
        for m in self.mats:
            me.materials.append(get_mat(m))
        me.uv_layers[0].name = "UVMap"
        me.shade_smooth()
        if hasattr(me, "set_sharp_from_angle"):
            me.set_sharp_from_angle(angle=math.radians(35))
        return me

    # ---- deck-conforming helpers
    def loft_patch(self, x0, x1, ya, yb, t, mat, sink=0.003, dx=0.06, dy=0.05, tank=False, ofs=0.0):
        """Thin skin on the deck between y=ya(x) and y=yb(x), x in [x0,x1]; walls sink into the deck."""
        nx = max(2, int(math.ceil((x1 - x0) / dx)))
        grid = []
        for i in range(nx + 1):
            x = x0 + (x1 - x0) * i / nx
            a, b = ya(x), yb(x)
            if b - a < 0.005:
                b = a + 0.005
            ny = max(1, int(math.ceil((b - a) / dy)))
            row = []
            for j in range(ny + 1):
                y = a + (b - a) * j / ny
                z = dz(x, y, tank)
                if z is None:
                    z = dz(x, y * 0.98, tank) or 0.3
                row.append((x, y, z + ofs))
            grid.append(row)
        # equalise row lengths by using the max count for a rectangular topology
        ny = max(len(r) for r in grid) - 1
        full = []
        for i in range(nx + 1):
            x = x0 + (x1 - x0) * i / nx
            a, b = ya(x), yb(x)
            if b - a < 0.005:
                b = a + 0.005
            row = []
            for j in range(ny + 1):
                y = a + (b - a) * j / ny
                z = dz(x, y, tank)
                if z is None:
                    z = dz(x, y * 0.98, tank) or 0.3
                row.append((x, y, z + ofs))
            full.append(row)
        top = [[self.V((x, y, z + t)) for x, y, z in row] for row in full]
        bot = [[self.V((x, y, z - sink)) for x, y, z in row] for row in full]
        for i in range(nx):
            for j in range(ny):
                self.face((top[i][j], top[i][j + 1], top[i + 1][j + 1], top[i + 1][j]), mat)
        for i in range(nx):
            for j in range(ny):
                self.face((bot[i][j], bot[i + 1][j], bot[i + 1][j + 1], bot[i][j + 1]), mat)
        # walls: x ends and y sides
        for i in (0, nx):
            for j in range(ny):
                self.face((top[i][j], top[i][j + 1], bot[i][j + 1], bot[i][j]), mat)
        for j in (0, ny):
            for i in range(nx):
                self.face((top[i][j], top[i + 1][j], bot[i + 1][j], bot[i][j]), mat)

    def pad(self, cx, cy, sx, sy, t, mat, rot=0.0, r=0.012, sink=0.004, lift=0.0):
        """Rounded-rect prism standing on the deck at (cx,cy), top follows the highest deck sample."""
        c, s = math.cos(rot), math.sin(rot)
        pts = []
        n = 4
        for (qx, qy, a0) in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
            ccx, ccy = qx * (sx / 2 - r), qy * (sy / 2 - r)
            for k in range(n + 1):
                a = math.radians(a0 + 90 * k / n)
                pts.append((ccx + r * math.cos(a), ccy + r * math.sin(a)))
        pts = [(cx + px * c - py * s, cy + px * s + py * c) for px, py in pts]
        zs = [dz(px, py) for px, py in pts] + [dz(cx, cy)]
        zs = [z for z in zs if z is not None]
        self.prism(pts, min(zs) - sink, max(zs) + t + lift, mat)
        return max(zs) + t + lift


def main():
    global hull, bvh_hull, bvh_tank
    out = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
    for n in OWNED:
        ob = bpy.data.objects.get(n)
        if ob:
            old = ob.data
            bpy.data.objects.remove(ob, do_unlink=True)
            if old and old.users == 0:
                bpy.data.meshes.remove(old)
    hull = bpy.data.objects["Hull"]
    dg = bpy.context.evaluated_depsgraph_get()
    bvh_hull = BVHTree.FromObject(hull, dg)
    tk = bpy.data.objects.get("CockpitFittings")
    bvh_tank = BVHTree.FromObject(tk, dg) if tk else None

    # ---- scene anchors (fall back to constants when the owning part is absent)
    case = bpy.data.objects.get("CaseTrunk")
    if case:
        cp = [case.matrix_world @ v.co for v in case.data.vertices]
        c_x0, c_x1 = min(p.x for p in cp), max(p.x for p in cp)
        c_hw = max(abs(p.y) for p in cp if p.z > 0.2)
        c_top = max(p.z for p in cp)
    else:
        c_x0, c_x1, c_hw, c_top = -0.51, -0.01, 0.06, 0.508
    mast = bpy.data.objects.get("Mast")
    pm = bpy.data.objects.get("Pivot_Mast")
    m_cx = (pm.matrix_world.translation.x - 0.018) if pm else 0.282
    if mast:
        mp = [mast.matrix_world @ v.co for v in mast.data.vertices]
        low = [p for p in mp if p.z < min(q.z for q in mp) + 0.06]
        m_cx = (min(p.x for p in low) + max(p.x for p in low)) / 2
        m_a = (max(p.x for p in low) - min(p.x for p in low)) / 2
        m_b = max(abs(p.y) for p in low)
    else:
        m_a, m_b = 0.068, 0.039

    SS, RB, CF, RP, GC, NS = ("Mat_Stainless", "Mat_Rubber", "Mat_Carbon_Twill", "Mat_Rope", "Mat_Gelcoat_White", "Mat_Nonskid")
    objs = {}

    # ================================================================== Hull_Nonskid
    b = B("Hull_Nonskid", [NS])
    hs = lambda x: yg(x) - 0.22 - 0.075            # inside the step ramp
    cen = lambda x: yg(x) - 0.455                  # inside the cockpit tanks
    T = 0.003
    b.loft_patch(-2.60, -2.33, lambda x: -hs(x), hs, T, NS)                  # aft of tanks, full width
    b.loft_patch(-2.33, c_x0 - 0.045, lambda x: -cen(x), cen, T, NS)         # between tanks, aft of the case
    for sg in (1, -1):                                                         # case flanks
        f = (lambda x: c_hw + 0.03) if sg > 0 else (lambda x: -cen(x))
        g = cen if sg > 0 else (lambda x: -(c_hw + 0.03))
        b.loft_patch(c_x0 - 0.045, -0.14, f, g, T, NS)
        f2 = (lambda x: c_hw + 0.03) if sg > 0 else (lambda x: -hs(x))
        g2 = hs if sg > 0 else (lambda x: -(c_hw + 0.03))
        b.loft_patch(-0.14, 0.0, f2, g2, T, NS)
    for sg in (1, -1):                                                         # tank tops
        lo = (lambda x: yg(x) - 0.36) if sg > 0 else (lambda x: -(yg(x) - 0.255))
        hi = (lambda x: yg(x) - 0.255) if sg > 0 else (lambda x: -(yg(x) - 0.36))
        b.loft_patch(-2.20, -0.27, lo, hi, 0.003, NS, tank=True, dx=0.07, dy=0.03)
    objs["Hull_Nonskid"] = b

    # ================================================================== Hull_Bulkheads (caps seen from above)
    b = B("Hull_Bulkheads", [GC])
    for x0, x1, nm in ((0.035, 0.07, "fwd"), (-2.47, -2.44, "aft")):
        w = (lambda x: -hs(x))
        h_ = hs
        b.loft_patch(x0, x1, w, h_, 0.010, GC, dx=0.01, dy=0.04, ofs=0.0 if nm == "fwd" else 0.003)
    objs["Hull_Bulkheads"] = b

    # ================================================================== Hull_Case_Top
    b = B("Hull_Case_Top", [GC, CF, RB])
    hx0, hx1 = c_x0 - 0.03, c_x1 + 0.03
    for sg in (1, -1):   # base collar (fillet bead) around the case at the sole
        ya, yb = c_hw + 0.002, c_hw + 0.030
        pts = [(hx0, sg * ya), (hx1, sg * ya), (hx1, sg * yb), (hx0, sg * yb)]
        pts = pts if sg > 0 else pts[::-1]
        b.prism(pts[::-1] if sg > 0 else pts[::-1], min(dz(x, y) for x, y in pts) - 0.004, max(dz(x, y) for x, y in pts) + 0.016, GC)
    for x0, x1 in ((hx0, c_x0 - 0.002), (c_x1 + 0.002, hx1)):
        pts = [(x0, -c_hw - 0.002), (x1, -c_hw - 0.002), (x1, c_hw + 0.002), (x0, c_hw + 0.002)]
        b.prism(pts, min(dz(x, y) for x, y in pts) - 0.004, max(dz(x, y) for x, y in pts) + 0.016, GC)
    cap = [(c_x0 - 0.012, -c_hw - 0.012), (c_x1 + 0.012, -c_hw - 0.012), (c_x1 + 0.012, c_hw + 0.012), (c_x0 - 0.012, c_hw + 0.012)]
    b.prism(cap, c_top - 0.002, c_top + 0.006, CF)                               # carbon case-top cap
    slot = [(c_x0 + 0.06, -c_hw + 0.022), (c_x1 - 0.06, -c_hw + 0.022), (c_x1 - 0.06, c_hw - 0.022), (c_x0 + 0.06, c_hw - 0.022)]
    b.prism(slot, c_top + 0.005, c_top + 0.009, RB)                              # rubber slot pad
    objs["Hull_Case_Top"] = b

    # ================================================================== Hull_Step_Partners (mast step)
    b = B("Hull_Step_Partners", [GC, SS, RB])
    zd = max(dz(m_cx + dx, dy) for dx in (-0.1, 0, 0.1) for dy in (-0.06, 0, 0.06))
    zl = min(dz(m_cx + dx, dy) for dx in (-0.1, 0, 0.1) for dy in (-0.06, 0, 0.06))
    zt = zd + 0.022
    ai, bi = m_a + 0.006, m_b + 0.006
    r0 = b.ellipse_ring(m_cx, 0, ai + 0.045, bi + 0.032, zl - 0.004)   # base of collar
    r1 = b.ellipse_ring(m_cx, 0, ai + 0.022, bi + 0.014, zt)             # top outer
    r2 = b.ellipse_ring(m_cx, 0, ai, bi, zt)                              # top inner
    r3 = b.ellipse_ring(m_cx, 0, ai, bi, zd + 0.001)                      # inner floor
    n = len(r0)
    for i in range(n):
        j = (i + 1) % n
        b.face((r0[i], r0[j], r1[j], r1[i]), GC)
        b.face((r1[i], r1[j], r2[j], r2[i]), GC)
        b.face((r2[i], r2[j], r3[j], r3[i]), GC)
    b.face(r3[::-1], GC)
    b.face(r0[::-1], GC)
    sp = b.ellipse_ring(m_cx, 0, ai - 0.002, bi - 0.002, zd + 0.001)
    sp2 = b.ellipse_ring(m_cx, 0, ai - 0.002, bi - 0.002, zd + 0.005)
    b.ring_loft([sp, sp2], SS)                                             # stainless step plate
    for sg in (1, -1):    # halyard jammers either side, forward of the mast
        x, y = m_cx + 0.17, sg * 0.10
        top = b.pad(x, y, 0.075, 0.042, 0.010, RB, rot=sg * 0.25, r=0.012)
        for k in (-1, 1):
            b.cyl((x + k * 0.016, y - 0.012, top + 0.006), (x + k * 0.016, y + 0.012, top + 0.006), 0.009, 12, SS)
        fx = x - 0.055
        ft = b.pad(fx, y, 0.040, 0.028, 0.005, SS, r=0.008, sink=0.004)       # base plate seated on the deck
        b.eye(fx, y, ft, (1, 0, 0), 0.010, 0.0028)                             # eye lead runs fore-aft to the jammer
    objs["Hull_Step_Partners"] = b

    # ================================================================== Hull_Chainplate_Pads (front wing mount)
    b = B("Hull_Chainplate_Pads", [CF, SS])
    cx = 0.28
    for sg in (1, -1):
        cy = sg * (yg(cx) - 0.105)
        top = b.pad(cx, cy, 0.17, 0.13, 0.006, CF, r=0.02, sink=0.006)
        b.pad(cx, cy, 0.09, 0.06, 0.004, SS, r=0.008, sink=0.0, lift=0.006)
        for dxs, dys in ((-0.03, -0.02), (0.03, -0.02), (-0.03, 0.02), (0.03, 0.02)):
            zb = top + 0.010
            b.cyl((cx + dxs, cy + dys, zb - 0.002), (cx + dxs, cy + dys, zb + 0.003), 0.005, 10, SS, r1=0.0035)
    objs["Hull_Chainplate_Pads"] = b

    # ================================================================== Hull_Deck_Hardware
    b = B("Hull_Deck_Hardware", [SS, RB, RP])
    # mainsheet ratchet block on a rope strop through a deck padeye, sole centreline
    mx = -1.35
    z0 = dz(mx, 0) + 0.003
    pt = b.pad(mx, 0, 0.06, 0.04, 0.004, SS, r=0.01, sink=0.003)
    ez = b.eye(mx, 0, pt, (1, 0, 0), 0.011, 0.003)
    b.torus((mx + 0.02, 0, ez + 0.0196), (0, 1, 0), 0.028, 0.0035, 20, 6, RP)        # strop threads the eye
    bx, bz = mx + 0.06, z0 + 0.030
    b.cyl((bx, -0.007, bz), (bx, 0.007, bz), 0.019, 16, RB)                          # sheave
    for sg in (-1, 1):
        b.cyl((bx, sg * 0.0085, bz), (bx, sg * 0.0115, bz), 0.025, 16, SS)           # cheeks
    b.cyl((bx, -0.0115, bz + 0.0), (bx, 0.0115, bz), 0.004, 8, SS)                   # axle
    # cam cleats on the tank tops (jib/spinnaker sheet), one pair per side, plus a fairlead
    for sg in (1, -1):
        for x in (-1.25, -0.60):
            y = sg * (yg(x) - 0.31)
            z = dz(x, y, tank=True) + 0.003
            c = math.cos(0.0)
            pts = [(x - 0.035, y - 0.02), (x + 0.035, y - 0.02), (x + 0.035, y + 0.02), (x - 0.035, y + 0.02)]
            b.prism([(px, py) for px, py in pts], z - 0.004, z + 0.012, RB)
            for k in (-1, 1):
                b.cyl((x + k * 0.016, y - 0.011, z + 0.016), (x + k * 0.016, y + 0.011, z + 0.016), 0.008, 12, SS)
        xf = -1.85
        yf = sg * (yg(xf) - 0.31)
        zf = dz(xf, yf, tank=True) + 0.003
        ft = b.pad(xf, yf, 0.05, 0.03, 0.006, SS, r=0.008, sink=0.004)
        b.eye(xf, yf, ft, (1, 0, 0), 0.011, 0.003)
    # jib tack padeye on the foredeck
    px = 2.30
    zt_ = dz(px, 0) + 0.002
    pt = b.pad(px, 0, 0.05, 0.035, 0.004, SS, r=0.008, sink=0.003)
    b.eye(px, 0, pt, (1, 0, 0), 0.012, 0.003)
    # sole drain bungs (rubber plug, stainless rim) aft
    for sg in (1, -1):
        bxp, byp = -2.52, sg * 0.20
        zb = dz(bxp, byp) + 0.003
        b.cyl((bxp, byp, zb - 0.004), (bxp, byp, zb + 0.004), 0.022, 20, RB)
        b.torus((bxp, byp, zb + 0.003), (0, 0, 1), 0.024, 0.0025, 20, 6, SS)
    objs["Hull_Deck_Hardware"] = b

    # ================================================================== Hull_Transom_Details
    b = B("Hull_Transom_Details", [RB, SS])
    for sg in (1, -1):
        y = sg * 0.31
        for zc in (0.285,):
            p, n = transom_hit(y, zc)
            if p is None:
                continue
            ex = Vector((n.x, n.y, 0)).normalized() * -1   # outward normal faces aft
            ex = Vector((n.x, n.y, n.z))
            ey = Vector((0, 1, 0))
            ez = ex.cross(ey).normalized()
            ey = ez.cross(ex).normalized()
            b.obox(p + ex * 0.0035, ex, ey, ez, 0.007, 0.17, 0.062, RB)                    # rubber flap
            b.obox(p + ex * 0.0055 + ez * 0.036, ex, ey, ez, 0.011, 0.18, 0.012, SS)       # top retaining strip
    objs["Hull_Transom_Details"] = b

    # ================================================================== Hull_Bow_Fitting
    b = B("Hull_Bow_Fitting", [SS, RB])
    zs_ = [0.60, 0.56, 0.52, 0.48, 0.44, 0.40]
    rings = []
    for z in zs_:
        p, n = stem_hit(z)
        if p is None:
            continue
        n = Vector((n.x, 0, n.z)).normalized()
        q = p + n * 0.0035
        rings.append((q, n))
    for q, n in rings:
        pass
    # stem band: strip 36 mm wide following the stem face
    if len(rings) >= 2:
        verts = [(b.V(q + Vector((0, -0.018, 0))), b.V(q + Vector((0, 0.018, 0))),
                  b.V(q - n * 0.004 + Vector((0, 0.018, 0))), b.V(q - n * 0.004 + Vector((0, -0.018, 0)))) for q, n in rings]
        b.ring_loft([list(v) for v in verts], SS)
        q, n = rings[2] if len(rings) > 2 else rings[-1]
        b.torus(q + n * 0.010, Vector((0, 1, 0)), 0.014, 0.0035, 16, 6, SS)           # stem eye
    # deck stem-head plate
    for x in (2.60,):
        zt2 = dz(x, 0)
        if zt2 is not None:
            pt = b.pad(x, 0, 0.10, 0.07, 0.004, SS, r=0.015, sink=0.004)
            b.eye(x + 0.02, 0, pt, (1, 0, 0), 0.012, 0.0032)
    objs["Hull_Bow_Fitting"] = b

    # ---------------------------------------------------------------- link
    exp = bpy.data.collections.get("EXPORT_HULL")
    deck = bpy.data.collections.get("Deck") or bpy.data.collections.new("Deck")
    hw = bpy.data.collections.get("Hardware") or bpy.data.collections.new("Hardware")
    for c in (deck, hw):
        if exp and c.name not in exp.children and c.name != "EXPORT_HULL":
            try:
                exp.children.link(c)
            except RuntimeError:
                pass
    tris = {}
    for name, bd in objs.items():
        me = bd.finish()
        ob = bpy.data.objects.new(name, me)
        (deck if name in ("Hull_Nonskid", "Hull_Bulkheads", "Hull_Case_Top", "Hull_Step_Partners") else hw).objects.link(ob)
        tris[name] = sum(len(p.vertices) - 2 for p in me.polygons)
    print("@@DETAIL tris", sum(tris.values()), tris)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out, compress=True)
    print("@@SAVED", out)


main()
