"""Topaz (2015, Hoek / Holland Jachtbouw) deck fittings and superstructure. build(bpy, cad, P) -> dict of attachment points.

Frame: P's frame (+X bow, +Y up, +Z starboard, origin keel-bottom). Geometry is generated in that frame and mapped to
Blender (x, -z, y) on creation, matching cad.gltf_to_blender. All objects are named Deck_* and go to EXPORT_HULL.
Layout (stern to bow, re-measured from the Hoek J8 plan, 21.69 px/m, +-0.15 m): aft cockpit -15.3..-12.0, aft house
-12.1..-9.2 (0.78 m), helm post -8.5, main cockpit -7.3..-3.6 with side window boxes to z 1.9, windowed main house
-3.7..0.0 (1.0 m), winch rows abeam the mast, green flush hatches, halyard winch bank 4.6..7.2, foredeck hatches 11..16.
Houses/coamings are varnished teak with arched green-tinted windows. Bulwark and cap rail belong to the hull.
Also exposes make_teak_deck_material() -> 'Deck_TeakPlank' (procedural: planks follow the margin plank, dark caulk
seams, king-plank-side nibbing) for the hull agent's deck slab.
"""
import math

import bmesh


def _params():
    try:
        from . import params as P_
    except Exception:
        import params as P_
    return P_


# --------------------------------------------------------------------------- vector helpers
def _sub(a, b):
    return [a[i] - b[i] for i in range(3)]


def _cross(a, b):
    return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]


def _dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def _unit(a):
    L = math.sqrt(_dot(a, a)) or 1e-9
    return [v / L for v in a]


# --------------------------------------------------------------------------- geometry kit
class Geo:
    def __init__(self, name, mats):
        self.name = name
        self.mats = list(mats)
        self.bm = bmesh.new()

    def _mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    @staticmethod
    def _b(p):
        return (p[0], -p[2], p[1])

    def loft(self, rings, mat, wrap_rings=False, caps=True):
        """rings: list of closed point rings (equal length, glTF coords). Quads between rings, ngon caps."""
        bm = self.bm
        mi = self._mi(mat)
        vr = [[bm.verts.new(self._b(p)) for p in r] for r in rings]
        n = len(rings[0])
        pairs = list(range(len(vr) - 1)) + ([len(vr) - 1] if wrap_rings else [])
        for i in pairs:
            a, b = vr[i], vr[(i + 1) % len(vr)]
            for j in range(n):
                k = (j + 1) % n
                try:
                    f = bm.faces.new((a[j], a[k], b[k], b[j]))
                    f.material_index = mi
                except ValueError:
                    pass
        if caps and not wrap_rings:
            for r in (vr[0], vr[-1]):
                try:
                    f = bm.faces.new(r)
                    f.material_index = mi
                except ValueError:
                    pass
        # weld inside this primitive only (never across primitives: that makes non-manifold edges)
        bmesh.ops.remove_doubles(bm, verts=[v for r in vr for v in r if v.is_valid], dist=1e-5)

    def box(self, c, size, mat, yaw=0.0):
        sx, sy, sz = size[0] / 2, size[1] / 2, size[2] / 2
        cs, sn = math.cos(yaw), math.sin(yaw)

        def P(dx, dy, dz):
            return (c[0] + dx * cs - dz * sn, c[1] + dy, c[2] + dx * sn + dz * cs)
        lo = [P(-sx, -sy, -sz), P(sx, -sy, -sz), P(sx, -sy, sz), P(-sx, -sy, sz)]
        hi = [P(-sx, sy, -sz), P(sx, sy, -sz), P(sx, sy, sz), P(-sx, sy, sz)]
        self.loft([lo, hi], mat)

    def slab(self, x0, x1, z0, z1, y, h, mat):
        self.box(((x0 + x1) / 2, y + h / 2, (z0 + z1) / 2), (abs(x1 - x0), h, abs(z1 - z0)), mat)

    def cyl(self, p0, p1, r0, r1=None, n=10, mat=None):
        self.revolve(p0, p1, [(0.0, r0), (1.0, r0 if r1 is None else r1)], n, mat)

    def revolve(self, p0, p1, profile, n, mat, caps=True):
        """profile: [(t 0..1 along p0->p1, radius)]"""
        a = [p1[i] - p0[i] for i in range(3)]
        L = math.sqrt(sum(v * v for v in a)) or 1e-6
        a = [v / L for v in a]
        ref = (0, 1, 0) if abs(a[1]) < 0.9 else (1, 0, 0)
        u = _unit(_cross(ref, a))
        v_ = _cross(a, u)
        rings = []
        for t, r in profile:
            c = [p0[i] + a[i] * L * t for i in range(3)]
            ring = []
            for k in range(n):
                th = 2 * math.pi * k / n
                ring.append(tuple(c[i] + r * (math.cos(th) * u[i] + math.sin(th) * v_[i]) for i in range(3)))
            rings.append(ring)
        self.loft(rings, mat, caps=caps)

    def torus(self, c, axis, R, r, M, n, mat):
        a = axis
        ref = (0, 1, 0) if abs(a[1]) < 0.9 else (1, 0, 0)
        u = _unit(_cross(ref, a))
        w = _cross(a, u)
        rings = []
        for i in range(M):
            ph = 2 * math.pi * i / M
            d = [math.cos(ph) * u[k] + math.sin(ph) * w[k] for k in range(3)]
            cc = [c[k] + R * d[k] for k in range(3)]
            ring = []
            for j in range(n):
                th = 2 * math.pi * j / n
                ring.append(tuple(cc[k] + r * (math.cos(th) * d[k] + math.sin(th) * a[k]) for k in range(3)))
            rings.append(ring)
        self.loft(rings, mat, wrap_rings=True, caps=False)

    def tube(self, path, r, n, mat, caps=True):
        """Round tube along a 3D polyline (parallel-transport frames). r: float or [(t,radius)] profile by arc fraction."""
        m = len(path)
        tans = []
        for i in range(m):
            a, b = path[max(i - 1, 0)], path[min(i + 1, m - 1)]
            tans.append(_unit(_sub(b, a)))
        L = [0.0]
        for i in range(1, m):
            L.append(L[-1] + math.sqrt(_dot(_sub(path[i], path[i - 1]), _sub(path[i], path[i - 1]))))
        tot = L[-1] or 1.0
        t0 = tans[0]
        ref = (0, 1, 0) if abs(t0[1]) < 0.9 else (1, 0, 0)
        u = _unit(_cross(ref, t0))
        rings = []
        for i in range(m):
            t = tans[i]
            d = _dot(u, t)
            u = _unit([u[k] - d * t[k] for k in range(3)])
            v = _cross(t, u)
            if isinstance(r, (int, float)):
                rad = r
            else:
                f = L[i] / tot
                rad = r[-1][1]
                for (ta, ra), (tb, rb) in zip(r[:-1], r[1:]):
                    if ta <= f <= tb:
                        rad = ra + (rb - ra) * (f - ta) / max(tb - ta, 1e-9)
                        break
            rings.append([tuple(path[i][k] + rad * (math.cos(2 * math.pi * j / n) * u[k] + math.sin(2 * math.pi * j / n) * v[k])
                                for k in range(3)) for j in range(n)])
        self.loft(rings, mat, caps=caps)

    def prism(self, poly, axis, c0, c1, mat, origin=(0.0, 0.0)):
        """Extrude a convex 2D polygon [(u,v)] between c0 and c1 along axis 'z' (u=x,v=y), 'x' (u=z,v=y) or 'y' (u=x,v=z)."""
        def m(u, v, c):
            u += origin[0]
            v += origin[1]
            if axis == "z":
                return (u, v, c)
            if axis == "x":
                return (c, v, u)
            return (u, c, v)
        self.loft([[m(u, v, c0) for u, v in poly], [m(u, v, c1) for u, v in poly]], mat)

    def frame2(self, outer, inner, axis, c0, c1, mat, origin=(0.0, 0.0)):
        """Closed picture-frame ring between two same-length 2D polygons, extruded c0..c1 (see prism for axes)."""
        def m(p, c):
            u, v = p[0] + origin[0], p[1] + origin[1]
            if axis == "z":
                return (u, v, c)
            if axis == "x":
                return (c, v, u)
            return (u, c, v)
        rings = [[m(o, c0), m(o, c1), m(i, c1), m(i, c0)] for o, i in zip(outer, inner)]
        self.loft(rings, mat, wrap_rings=True, caps=False)

    def sweep(self, path, sect, y0, mat, closed=True):
        """Section [(offset_outward, dy)] swept along a plan path [(x,z)] at base height y0(x). Closed paths wrap."""
        n = len(path)
        area = 0.0
        for i in range(n):
            a, b = path[i], path[(i + 1) % n]
            area += a[0] * b[1] - b[0] * a[1]
        sgn = 1.0 if area > 0 else -1.0
        rings = []
        for i in range(n):
            if closed:
                p, q = path[(i - 1) % n], path[(i + 1) % n]
            else:
                p, q = path[max(i - 1, 0)], path[min(i + 1, n - 1)]
            tx, tz = q[0] - p[0], q[1] - p[1]
            tl = math.hypot(tx, tz) or 1.0
            nx, nz = sgn * tz / tl, -sgn * tx / tl
            x, z = path[i]
            y = y0(x)
            rings.append([(x + nx * o, y + dy, z + nz * o) for o, dy in sect])
        self.loft(rings, mat, wrap_rings=closed, caps=not closed)

    def ribbon(self, pts, y0, w, h, mat, ycap=None):
        """Rectangular-section strip along plan path pts [(x,z)], base height y0(x), width w, height h."""
        self.sweep(pts, [(-w / 2, 0.0), (w / 2, 0.0), (w / 2, h), (-w / 2, h)], y0, mat, closed=False)

    def finish(self, collection, cad, bpy):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        # box-projection UVs (1 UV unit = 1 m), per face by dominant normal axis (Blender frame, Z up)
        uvl = bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            n = f.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            for lp in f.loops:
                c = lp.vert.co
                if az >= ax and az >= ay:
                    lp[uvl].uv = (c.x, c.y)
                elif ax >= ay:
                    lp[uvl].uv = (c.y, c.z)
                else:
                    lp[uvl].uv = (c.x, c.z)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me)
        n = len(me.polygons)
        bm.free()
        for m in self.mats:
            me.materials.append(m)
        cad.set_auto_smooth(me, 35.0)
        ob = bpy.data.objects.new(self.name, me)
        cad.link_to_collection(ob, collection)
        return n


# --------------------------------------------------------------------------- 2D helpers
def rrect(x0, x1, hw, r_aft, r_fwd, seg=5):
    """Rounded rectangle plan outline CCW in the (x, z) plane; different corner radii aft and forward."""
    pts = []
    for cx, cz, r, a0 in ((x1 - r_fwd, hw - r_fwd, r_fwd, 0), (x0 + r_aft, hw - r_aft, r_aft, 90),
                          (x0 + r_aft, -hw + r_aft, r_aft, 180), (x1 - r_fwd, -hw + r_fwd, r_fwd, 270)):
        for k in range(seg):
            th = math.radians(a0 + 90.0 * k / (seg - 1))
            pts.append((cx + r * math.cos(th), cz + r * math.sin(th)))
    return pts


def arch(w, h, rise, n=6, du=0.0, dv=0.0):
    """Convex arched-window polygon, u in [-w/2, w/2], v in [0, h]; matching point counts for any size."""
    pts = [(-w / 2, 0.0), (w / 2, 0.0), (w / 2, h - rise)]
    for k in range(1, n):
        th = math.pi * k / n
        pts.append(((w / 2) * math.cos(th), h - rise + rise * math.sin(th)))
    pts.append((-w / 2, h - rise))
    return [(u + du, v + dv) for u, v in pts]


def disc(r, n=14):
    return [(r * math.cos(2 * math.pi * k / n), r * math.sin(2 * math.pi * k / n)) for k in range(n)]


# --------------------------------------------------------------------------- materials
def _rgba(c):
    return (c[0], c[1], c[2], 1.0)


def _mat(cad, bpy, name, rgb, rough, metal=0.0, coat=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    cad._get_bsdf(m)
    b = cad._get_bsdf(m)
    cad._set_input(b, ["Base Color"], _rgba(rgb))
    cad._set_input(b, ["Roughness"], rough)
    cad._set_input(b, ["Metallic"], metal)
    cad._set_input(b, ["Coat Weight", "Clearcoat"], coat)
    cad._set_input(b, ["Coat Roughness", "Clearcoat Roughness"], 0.05)
    m.diffuse_color = _rgba(rgb)
    return m


def _grain_mat(bpy, name, c1, c2, rough=0.24, coat=0.8, stretch=(1.0, 26.0, 26.0), seam=None):
    """Procedural varnished-wood grain (object coords, streaks run along x) with a clear coat."""
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    N, L = nt.nodes, nt.links
    out = N.new("ShaderNodeOutputMaterial")
    bsdf = N.new("ShaderNodeBsdfPrincipled")
    tc = N.new("ShaderNodeTexCoord")
    mp = N.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = stretch
    noise = N.new("ShaderNodeTexWave")
    noise.wave_type = "BANDS"
    noise.bands_direction = "DIAGONAL"
    noise.wave_profile = "SIN"
    noise.inputs["Scale"].default_value = 1.0
    noise.inputs["Distortion"].default_value = 1.6
    noise.inputs["Detail"].default_value = 2.0
    noise.inputs["Detail Scale"].default_value = 3.0
    ramp = N.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.30
    ramp.color_ramp.elements[0].color = (c1[0], c1[1], c1[2], 1)
    ramp.color_ramp.elements[1].position = 0.7
    ramp.color_ramp.elements[1].color = (c2[0], c2[1], c2[2], 1)
    L.new(tc.outputs["Object"], mp.inputs["Vector"])
    L.new(mp.outputs["Vector"], noise.inputs["Vector"])
    L.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    L.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Base Color"].default_value = (c1[0] * 0.8 + c2[0] * 0.2, c1[1] * 0.8 + c2[1] * 0.2, c1[2] * 0.8 + c2[2] * 0.2, 1.0)
    for key in ("Coat Weight", "Clearcoat"):
        if key in bsdf.inputs:
            bsdf.inputs[key].default_value = coat
            break
    L.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    m.diffuse_color = (c1[0], c1[1], c1[2], 1)
    return m


def _hw_curve_nodes(nt, P, absy_socket, x_socket):
    """Node chain returning the deck half-breadth at x (sampled from P.deck_half_beam through a Float Curve)."""
    N, L = nt.nodes, nt.links
    x0, x1 = P.X_STERN, P.X_BOW
    mr = N.new("ShaderNodeMapRange")
    mr.inputs["From Min"].default_value = x0
    mr.inputs["From Max"].default_value = x1
    mr.inputs["To Min"].default_value = 0.0
    mr.inputs["To Max"].default_value = 1.0
    mr.clamp = True
    L.new(x_socket, mr.inputs["Value"])
    fc = N.new("ShaderNodeFloatCurve")
    cm = fc.mapping
    cm.clip_min_x, cm.clip_max_x, cm.clip_min_y, cm.clip_max_y = 0.0, 1.0, 0.0, 4.0
    cm.use_clip = True
    crv = cm.curves[0]
    K = 48
    pts = [(k / K, max(P.deck_half_beam(x0 + (x1 - x0) * k / K), 0.0)) for k in range(K + 1)]
    crv.points[0].location = pts[0]
    crv.points[1].location = pts[-1]
    for p in pts[1:-1]:
        crv.points.new(p[0], p[1])
    for p in crv.points:
        p.handle_type = "VECTOR"
    cm.update()
    L.new(mr.outputs["Result"], fc.inputs["Value"])
    return fc.outputs["Value"]


def make_teak_deck_material(bpy, edge_follow=True, name="Deck_TeakPlank", P=None):
    """Teak plank deck, geometry-free. edge_follow=True: planks run parallel to the margin plank (distance-to-edge
    coordinate, as in the Hoek plan), 7.5 cm rows, staggered 3 m butts, dark caulk; False: straight fore-aft planks."""
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    N = nt.nodes
    L = nt.links
    out = N.new("ShaderNodeOutputMaterial")
    bsdf = N.new("ShaderNodeBsdfPrincipled")
    tc = N.new("ShaderNodeTexCoord")
    sep = N.new("ShaderNodeSeparateXYZ")
    L.new(tc.outputs["Object"], sep.inputs["Vector"])
    brick = N.new("ShaderNodeTexBrick")
    brick.offset = 0.37
    brick.offset_frequency = 2
    brick.inputs["Scale"].default_value = 1.0
    brick.inputs["Brick Width"].default_value = 3.2
    brick.inputs["Row Height"].default_value = 0.075
    brick.inputs["Mortar Size"].default_value = 0.0030
    brick.inputs["Mortar Smooth"].default_value = 0.15
    brick.inputs["Bias"].default_value = 0.0
    brick.inputs["Color1"].default_value = (0.60, 0.44, 0.27, 1)
    brick.inputs["Color2"].default_value = (0.48, 0.33, 0.19, 1)
    brick.inputs["Mortar"].default_value = (0.020, 0.014, 0.010, 1)
    comb = N.new("ShaderNodeCombineXYZ")
    ok = False
    if edge_follow:
        try:
            P_ = P or _params()
            absy = N.new("ShaderNodeMath")
            absy.operation = "ABSOLUTE"
            L.new(sep.outputs["Y"], absy.inputs[0])
            hw = _hw_curve_nodes(nt, P_, absy.outputs["Value"], sep.outputs["X"])
            d = N.new("ShaderNodeMath")
            d.operation = "SUBTRACT"
            L.new(hw, d.inputs[0])
            L.new(absy.outputs["Value"], d.inputs[1])
            L.new(sep.outputs["X"], comb.inputs["X"])
            L.new(d.outputs["Value"], comb.inputs["Y"])
            ok = True
        except Exception as e:                                 # pragma: no cover
            print("@@deck: edge-following planks unavailable:", e, flush=True)
    if not ok:
        L.new(sep.outputs["X"], comb.inputs["X"])
        L.new(sep.outputs["Y"], comb.inputs["Y"])
    L.new(comb.outputs["Vector"], brick.inputs["Vector"])
    # grain streaks along each plank
    mp2 = N.new("ShaderNodeMapping")
    mp2.inputs["Scale"].default_value = (1.4, 90.0, 60.0)
    noise = N.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 1.0
    noise.inputs["Detail"].default_value = 7.0
    L.new(comb.outputs["Vector"], mp2.inputs["Vector"])
    L.new(mp2.outputs["Vector"], noise.inputs["Vector"])
    ramp = N.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.3
    ramp.color_ramp.elements[1].position = 0.75
    L.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    mix = N.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs[0].default_value = 0.30
    L.new(brick.outputs["Color"], mix.inputs[6])
    L.new(ramp.outputs["Color"], mix.inputs[7])
    L.new(mix.outputs[2], bsdf.inputs["Base Color"])
    bump = N.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.6
    bump.inputs["Distance"].default_value = 0.003
    L.new(brick.outputs["Fac"], bump.inputs["Height"])
    L.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    bsdf.inputs["Roughness"].default_value = 0.72
    bsdf.inputs["Base Color"].default_value = (0.54, 0.38, 0.23, 1.0)
    L.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    m.diffuse_color = (0.52, 0.37, 0.22, 1)
    return m


# --------------------------------------------------------------------------- layout constants (glTF x, metres)
BULWARK_H = 0.40                       # hull's bulwark top above deck (hull.py); cap rail sits here
AFT_HOUSE = (-12.1, -9.2, 1.16, 0.78)  # x0, x1, half width, wall height (Hoek plan)
FWD_HOUSE = (-3.7, 0.0, 1.42, 1.00)    # windowed main house
CK_AFT = (-15.3, -12.0)                # aft (runner) cockpit coaming x range, outer half width 1.10
CK_MID = (-7.3, -3.55)                 # main cockpit coaming x range, outer half width 1.42
MID_HW = 1.42
AFT_HW = 1.10
SIDEBOX = (-6.7, -3.5, 1.42, 1.90)     # window boxes outboard of the main cockpit: x0, x1, z0, z1
HELM_X = -8.5
COAMING_H = 0.35
MID_COAMING_H = 0.45
TRAVELLER_X = -15.7
FORESTAY_X = 11.8
# plan-drawing deck half breadth (scanned), used to keep outboard fittings the same distance from the deck edge
_HW_PLAN = [(-20.98, 0.81), (-19.14, 1.24), (-17.29, 1.66), (-15.45, 2.01), (-13.6, 2.28), (-11.76, 2.58), (-9.92, 2.81),
            (-8.07, 3.0), (-6.23, 3.135), (-4.38, 3.25), (-2.54, 3.296), (-0.7, 3.296), (1.15, 3.273), (2.99, 3.18),
            (4.84, 3.04), (6.68, 2.86), (8.53, 2.63), (10.37, 2.35), (12.21, 2.05), (14.06, 1.71), (15.9, 1.29),
            (17.75, 0.9), (19.59, 0.41)]


def _hw_plan(x):
    t = _HW_PLAN
    if x <= t[0][0]:
        return t[0][1]
    for (xa, ha), (xb, hb) in zip(t[:-1], t[1:]):
        if xa <= x <= xb:
            return ha + (hb - ha) * (x - xa) / (xb - xa)
    return t[-1][1]


# --------------------------------------------------------------------------- build
def build(bpy, cad, P):
    col = cad.ensure_collection("EXPORT_HULL")
    dy, dhw = P.deck_y, P.deck_half_beam
    teakdeck = make_teak_deck_material(bpy, True, "Deck_TeakPlank", P)
    teakstr = make_teak_deck_material(bpy, False, "Deck_TeakStraight", P)
    varn = _grain_mat(bpy, "Deck_VarnishedTeak", (0.30, 0.125, 0.045), (0.20, 0.075, 0.025), 0.2, 0.9)
    dkvarn = _grain_mat(bpy, "Deck_DarkVarnish", (0.18, 0.07, 0.025), (0.11, 0.04, 0.015), 0.22, 0.9)
    white = _mat(cad, bpy, "Deck_WhitePaint", (0.90, 0.91, 0.92), 0.24, 0.0, 0.7)
    grey = _mat(cad, bpy, "Deck_GreyPaint", (0.46, 0.48, 0.50), 0.30, 0.0, 0.5)
    glass = _mat(cad, bpy, "Deck_Glass", (0.035, 0.13, 0.09), 0.04, 0.25, 0.0)
    hatchgreen = _mat(cad, bpy, "Deck_HatchGreen", (0.30, 0.50, 0.33), 0.12, 0.0, 0.0)
    steel = cad.mat_metal("Deck_Stainless", (0.80, 0.82, 0.84), 0.22, 0.95)
    gold = cad.mat_metal("Deck_GoldTrim", (0.78, 0.58, 0.20), 0.28, 0.95)
    black = _mat(cad, bpy, "Deck_BlackPlastic", (0.025, 0.025, 0.028), 0.55)
    galv = _mat(cad, bpy, "Deck_Galvanised", (0.45, 0.46, 0.47), 0.55, 0.85)
    carbon = _mat(cad, bpy, "Deck_CarbonBlack", (0.03, 0.032, 0.036), 0.28, 0.3, 0.6)
    orange = _mat(cad, bpy, "Deck_LifebuoyOrange", (0.90, 0.22, 0.04), 0.45)
    yellow = _mat(cad, bpy, "Deck_StemYellow", (0.92, 0.70, 0.08), 0.28, 0.0, 0.5)
    pts, tris, objs = {}, {}, {}

    def geo(name, mats):
        g = Geo("Deck_" + name, mats)
        objs[name] = g
        return g

    def y_(x):
        return dy(x)

    def zo(x, z):
        """Outboard fitting z from the plan: keep the plan's distance from the deck edge (z>=1.45), else absolute."""
        if abs(z) < 1.45:
            return z
        s = 1.0 if z > 0 else -1.0
        return s * max(dhw(x) - max(_hw_plan(x) - abs(z), 0.3), 0.3)

    # =============================== deck planking details: king plank, margin plank, stem plate
    gpl = geo("Planking", [dkvarn, teakstr, yellow])
    # margin plank (covering board): dark varnished strip 0.28 wide, inner edge visible beside the cap rail
    xm0, xm1 = P.X_STERN + 0.35, P.X_BOW - 1.65
    xs_m = [xm0 + (xm1 - xm0) * i / 120 for i in range(121)]
    for s in (-1, 1):
        path = [(x, s * (dhw(x) - 0.24)) for x in xs_m]
        gpl.ribbon(path, lambda x: y_(x) + 0.0005, 0.28, 0.005, dkvarn)
    xt = xm0 - 0.02
    gpl.box((xt, y_(xt) + 0.0035, 0), (0.28, 0.007, 2 * (dhw(xt) - 0.24)), dkvarn)
    # king plank, 0.22 wide, nibbed (saw-tooth edges every 0.9 m where the side planks butt in), tapered at both ends
    xk0, xk1 = P.X_STERN + 0.9, P.X_BOW - 3.2
    ks = [xk0 + (xk1 - xk0) * i / 180 for i in range(181)]
    rings = []
    for i, x in enumerate(ks):
        tooth = abs(((x - xk0) / 0.45) % 2.0 - 1.0)                 # triangle wave 0..1
        w = min(0.11 + 0.025 * tooth, dhw(x) - 0.45)
        w = max(w, 0.02)
        yy = y_(x)
        rings.append([(x, yy + 0.0005, -w), (x, yy + 0.0005, w), (x, yy + 0.0045, w * 0.92), (x, yy + 0.0045, -w * 0.92)])
    gpl.loft(rings, teakstr)
    # yellow painted stem plate (photos: gold/yellow bow tip), x 19.7 .. tip
    xp0 = P.X_BOW - 1.65
    rings = []
    for k in range(13):
        x = xp0 + (P.X_BOW - 0.12 - xp0) * k / 12
        w = max(dhw(x) - 0.26, 0.05)
        yy = y_(x)
        rings.append([(x, yy + 0.001, -w), (x, yy + 0.001, w), (x, yy + 0.006, w * 0.95), (x, yy + 0.006, -w * 0.95)])
    gpl.loft(rings, yellow)

    # yellow painted stem cap on top of the bulwark cap rail (photos: bright yellow tip), both sides
    xs_y = [P.X_BOW - 1.9 + (1.9 - 0.30) * i / 16 for i in range(17)]
    for s in (-1, 1):
        path = [(x, s * (dhw(x) - 0.09)) for x in xs_y]
        gpl.ribbon(path, lambda x: y_(x) + BULWARK_H + 0.455 - 0.40 + 0.0012, 0.215, 0.006, yellow)

    # =============================== house construction
    def house(g_, x0, x1, hw, y0, h, r, mat):
        """Doghouse: rounded plan, vertical varnished sides, moulded cornice, low-camber roof. Returns top outline."""
        def ring(inset, y):
            rr = max(r - inset, 0.05)
            xa, xb, w = x0 + inset, x1 - inset, hw - inset
            return [(px, y, pz) for px, pz in rrect(xa, xb, w, rr, rr, 5)]
        rings = [ring(0.0, y0), ring(0.0, y0 + 0.14), ring(0.012, y0 + 0.14), ring(0.012, y0 + 0.17),
                 ring(0.0, y0 + 0.17), ring(0.0, y0 + h),                  # skirting + wall
                 ring(-0.035, y0 + h), ring(-0.035, y0 + h + 0.045), ring(0.015, y0 + h + 0.055),    # cornice
                 ring(0.22, y0 + h + 0.085), ring(0.45, y0 + h + 0.115), ring(0.62, y0 + h + 0.125)]
        g_.loft(rings, mat)
        return h + 0.125

    gha = geo("DeckhouseAft", [varn, dkvarn])
    gcf = geo("DeckhouseFwd", [varn, dkvarn])
    gw = geo("Glass", [glass])
    gf = geo("WindowFrames", [dkvarn, gold])

    def window(axis, sgn, pos, u0, v0, w, h, rise, fw=0.04):
        """Arched window with raised frame and glass; wall plane at `pos` (outward sgn)."""
        inner = arch(w, h, rise)
        outer = arch(w + 2 * fw, h + 2 * fw, rise + fw, du=0.0, dv=-fw)
        c0, c1 = pos - sgn * 0.012, pos + sgn * 0.026
        gf.frame2(outer, inner, axis, c0, c1, dkvarn, origin=(u0, v0))
        gw.prism(inner, axis, pos - sgn * 0.004, pos + sgn * 0.012, glass, origin=(u0, v0))

    def deckhouse(g_, spec, r, side_n, fwd_n, aft_n, yb_off=-0.03):
        x0, x1, hw, H = spec
        yb = y_(x0) + yb_off
        top = house(g_, x0, x1, hw, yb, H, r, varn)
        ytop = yb + H + 0.125
        flat0, flat1 = x0 + r + 0.05, x1 - r - 0.05
        gy, gh = yb + 0.33, max(0.36, H - 0.52)
        gr = min(0.14, gh * 0.35)
        wd = 0.66 if side_n <= 2 else 0.64
        # side windows (arched, panel stiles between)
        pitch = (flat1 - flat0) / side_n
        for s in (-1, 1):
            for i in range(side_n):
                xc = flat0 + pitch * (i + 0.5)
                window("z", s, s * hw, xc, gy, wd, gh, gr)
            for i in range(side_n + 1):
                xs_ = flat0 + pitch * i
                g_.box((xs_, yb + 0.17 + (H - 0.17) / 2 - 0.04, s * (hw + 0.006)), (0.05, H - 0.30, 0.016), dkvarn)
            g_.box(((x0 + x1) / 2, yb + 0.28, s * (hw + 0.006)), (x1 - x0 - 2 * r, 0.025, 0.014), dkvarn)   # waist bead
        # forward face windows
        for xe, nw in ((x1, fwd_n), (x0, aft_n)):
            if nw <= 0:
                continue
            d = 1 if xe == x1 else -1
            zspan = hw - r - 0.1
            p_ = 2 * zspan / nw
            for i in range(nw):
                zc = -zspan + p_ * (i + 0.5)
                window("x", d, xe, zc, gy, min(p_ - 0.10, 0.62), gh, gr)
        return yb, ytop, top

    ybA, ytA, topA = deckhouse(gha, AFT_HOUSE, 0.40, 2, 2, 0)
    ybF, ytF, topF = deckhouse(gcf, FWD_HOUSE, 0.40, 3, 3, 0)
    # aft house, aft face: companionway double doors (panelled) into the aft cockpit
    ax = AFT_HOUSE[0]
    for zc in (-0.30, 0.30):
        gha.box((ax - 0.018, ybA + 0.42, zc), (0.034, 0.62, 0.54), dkvarn)
        gha.box((ax - 0.036, ybA + 0.42, zc), (0.012, 0.50, 0.42), varn)
        gha.cyl((ax - 0.05, ybA + 0.38, zc + (0.19 if zc < 0 else -0.19)), (ax - 0.05, ybA + 0.52, zc + (0.19 if zc < 0 else -0.19)), 0.012, 0.012, 6, gold)
    # main house aft face: two panelled doors (into the saloon from the cockpit)
    fx = FWD_HOUSE[0]
    for zc in (-0.42, 0.42):
        gcf.box((fx - 0.018, ybF + 0.50, zc), (0.034, 0.78, 0.62), dkvarn)
        gcf.box((fx - 0.036, ybF + 0.62, zc), (0.012, 0.40, 0.46), varn)
        gcf.box((fx - 0.036, ybF + 0.30, zc), (0.012, 0.24, 0.46), varn)
        gcf.cyl((fx - 0.05, ybF + 0.50, zc + (0.24 if zc < 0 else -0.24)), (fx - 0.05, ybF + 0.50 + 0.14, zc + (0.24 if zc < 0 else -0.24)), 0.012, 0.012, 6, gold)

    # ---------------- hatches, skylights, grab rails on the roofs
    gk = geo("Hatches", [dkvarn, glass, steel, varn, black, hatchgreen, gold])

    def hatch(x, z, lx, wz, ybase, hh, lid_mat, frame=varn, handle=True, yaw=0.0):
        """Flush hatch: raised frame, lid panel, hinge barrels and a flush handle."""
        gk.box((x, ybase + hh / 2, z), (lx, hh, wz), frame, yaw)
        gk.box((x, ybase + hh + 0.004, z), (lx - 0.14, 0.012, wz - 0.14), lid_mat, yaw)
        if handle:
            gk.box((x + lx * 0.28, ybase + hh + 0.012, z), (0.12, 0.012, 0.035), steel, yaw)
        for sgn in (-1, 1):
            gk.cyl((x - lx * 0.46, ybase + hh + 0.004, z + sgn * wz * 0.3), (x - lx * 0.46, ybase + hh + 0.004, z + sgn * wz * 0.3 + sgn * 0.07),
                   0.012, 0.012, 6, steel)

    # aft house roof: companionway slider (aft) + skylight (fwd)
    xa0 = AFT_HOUSE[0]
    gk.slab(xa0 + 0.25, xa0 + 1.45, -0.55, 0.55, ytA, 0.07, dkvarn)
    gk.slab(xa0 + 0.30, xa0 + 1.40, -0.50, 0.50, ytA + 0.07, 0.016, varn)
    for zc in (-0.25, 0.25):
        gk.box((xa0 + 0.85, ytA + 0.092, zc), (0.9, 0.012, 0.012), dkvarn)
    gk.box((xa0 + 0.35, ytA + 0.09, 0), (0.04, 0.03, 0.30), steel)
    gk.slab(xa0 + 1.62, xa0 + 2.45, -0.40, 0.40, ytA, 0.05, dkvarn)
    gk.slab(xa0 + 1.72, xa0 + 2.35, -0.30, 0.30, ytA + 0.05, 0.010, glass)
    # main house roof: central skylight and starboard companionway slider
    xf0 = FWD_HOUSE[0]
    gk.slab(xf0 + 0.55, xf0 + 1.75, -0.62, 0.30, ytF, 0.07, dkvarn)
    gk.slab(xf0 + 0.65, xf0 + 1.65, -0.52, 0.20, ytF + 0.07, 0.012, glass)
    for xp in (xf0 + 0.85, xf0 + 1.15, xf0 + 1.45):
        gk.box((xp, ytF + 0.082, -0.16), (0.012, 0.012, 0.74), dkvarn)
    gk.slab(xf0 + 0.55, xf0 + 1.75, 0.42, 0.92, ytF, 0.06, dkvarn)
    gk.slab(xf0 + 0.62, xf0 + 1.68, 0.48, 0.86, ytF + 0.06, 0.014, varn)
    gk.box((xf0 + 0.58, ytF + 0.085, 0.67), (0.03, 0.03, 0.14), steel)
    # green flush hatches abeam the mast (plan: x 0.8..1.4, z +-0.46..1.0)
    for s_ in (-1, 1):
        hatch(1.1, s_ * 0.73, 0.62, 0.58, y_(1.1), 0.045, hatchgreen, varn)
    # halyard winch box ahead of the mast (plan: x 4.6..7.2, 1.1 wide, two cells)
    gk.slab(4.6, 7.2, -0.55, 0.55, y_(5.9), 0.07, varn)
    gk.slab(4.72, 5.9, -0.43, 0.43, y_(5.3) + 0.07, 0.008, dkvarn)
    gk.slab(6.02, 7.08, -0.43, 0.43, y_(6.5) + 0.07, 0.008, dkvarn)
    # foredeck hatches (plan): two square hatches, two trapezoid sail hatches, one small crew hatch
    for s_ in (-1, 1):
        hatch(11.15, s_ * 0.78, 0.72, 0.72, y_(11.15), 0.04, dkvarn, varn)
        zc = s_ * 0.68
        gk.loft([[(12.6, y_(12.6) + 0.0, zc - 0.47), (14.1, y_(14.1) + 0.0, zc - 0.37), (14.1, y_(14.1) + 0.045, zc - 0.37), (12.6, y_(12.6) + 0.045, zc - 0.47)],
                 [(12.6, y_(12.6) + 0.0, zc + 0.47), (14.1, y_(14.1) + 0.0, zc + 0.37), (14.1, y_(14.1) + 0.045, zc + 0.37), (12.6, y_(12.6) + 0.045, zc + 0.47)]], varn)
        gk.loft([[(12.72, y_(12.72) + 0.045, zc - 0.37), (13.98, y_(13.98) + 0.045, zc - 0.29), (13.98, y_(13.98) + 0.055, zc - 0.29), (12.72, y_(12.72) + 0.055, zc - 0.37)],
                 [(12.72, y_(12.72) + 0.045, zc + 0.37), (13.98, y_(13.98) + 0.045, zc + 0.29), (13.98, y_(13.98) + 0.055, zc + 0.29), (12.72, y_(12.72) + 0.055, zc + 0.37)]], dkvarn)
        gk.box((13.7, y_(13.7) + 0.062, zc), (0.12, 0.012, 0.035), steel)
    hatch(16.35, 0.45, 0.72, 0.42, y_(16.35), 0.04, dkvarn, varn)
    # lazarette hatches on the aft deck (plan: x -19.3..-18.2, z +-0.16..0.78) with flush ring handles
    for s_ in (-1, 1):
        hatch(-18.75, s_ * 0.47, 1.10, 0.62, y_(-18.75), 0.04, dkvarn, varn)
    # small aft side hatches (plan: x -12.0..-11.3, z 1.6..2.0)
    for s_ in (-1, 1):
        hatch(-11.65, zo(-11.65, s_ * 1.8), 0.70, 0.45, y_(-11.65), 0.04, dkvarn, varn)

    # stainless roof grab rails (U-shaped, tube bends) along each roof side
    gr = geo("GrabRails", [steel])
    for (x0, x1, hw, H), yt in ((AFT_HOUSE, ytA), (FWD_HOUSE, ytF)):
        for s in (-1, 1):
            z = s * (hw - 0.52)
            xa_, xb_ = x0 + 0.62, x1 - 0.62
            path = [(xa_, yt, z), (xa_, yt + 0.14, z), (xa_ + 0.07, yt + 0.19, z), (xb_ - 0.07, yt + 0.19, z), (xb_, yt + 0.14, z), (xb_, yt, z)]
            gr.tube(path, 0.016, 8, steel)
            for xp in (xa_, xb_):
                gr.cyl((xp, yt - 0.004, z), (xp, yt + 0.008, z), 0.03, 0.026, 10, steel)

    # =============================== cockpits
    gc = geo("Cockpit", [varn, teakstr, dkvarn, steel])

    def coaming(x0, x1, hw_out, r_aft, r_fwd, h):
        pth = rrect(x0, x1, hw_out - 0.06, r_aft, r_fwd, 6)
        gc.sweep(pth, [(-0.06, 0.0), (0.06, 0.0), (0.05, h), (-0.06, h)], y_, varn)
        gc.sweep(pth, [(-0.10, h - 0.004), (0.12, h - 0.004), (0.12, h + 0.03), (-0.10, h + 0.03)], y_, varn)
        gc.sweep(pth, [(-0.05, 0.0), (0.05, 0.0), (0.05, 0.03), (-0.05, 0.03)], y_, dkvarn)       # toe-rail base bead

    def grating(g_, x0, x1, z0, z1, yb, pitch=0.072, wslat=0.045, hh=0.026):
        g_.slab(x0, x1, z0, z1, yb, 0.008, dkvarn)
        n = int((z1 - z0) / pitch)
        for i in range(n):
            zc = z0 + pitch * (i + 0.5)
            g_.slab(x0, x1, zc - wslat / 2, zc + wslat / 2, yb + 0.008, hh, teakstr)
        for xb_ in (x0 + 0.15, (x0 + x1) / 2, x1 - 0.15):
            g_.slab(xb_ - 0.02, xb_ + 0.02, z0, z1, yb + 0.034, 0.012, dkvarn)

    a0, a1 = CK_AFT
    coaming(a0, a1, AFT_HW, 0.80, 0.22, COAMING_H)
    b0, b1 = CK_MID
    coaming(b0, b1, MID_HW, 0.50, 0.30, MID_COAMING_H)
    grating(gc, a0 + 0.55, a1 - 0.12, -0.62 * 1.4, 0.62 * 1.4, y_(-13.7) + 0.006, pitch=0.08)
    grating(gc, b0 + 0.20, b1 - 0.12, -1.26, 1.26, y_(-5.4) + 0.006, pitch=0.08)
    # aft cockpit: low varnished locker / cushion box (plan: brown block x -14.8..-14.2 ) and a cleat-rail along the aft coaming
    gc.slab(-14.85, -14.15, -0.34, 0.34, y_(-14.5), 0.30, varn)
    gc.slab(-14.89, -14.11, -0.38, 0.38, y_(-14.5) + 0.30, 0.03, varn)
    # main cockpit side window boxes (x -6.7..-3.5, z 1.42..1.90) with slit windows, brass louvre panel, cap rail
    sx0, sx1, sz0, sz1 = SIDEBOX
    for s in (-1, 1):
        zc = s * (sz0 + sz1) / 2
        gc.box(((sx0 + sx1) / 2, y_(-5.0) + 0.20, zc), (sx1 - sx0, 0.40, sz1 - sz0), varn)
        gc.box(((sx0 + sx1) / 2, y_(-5.0) + 0.415, zc), (sx1 - sx0 + 0.04, 0.03, sz1 - sz0 + 0.04), varn)
        for xw in (-5.75, -4.55):
            inner = [(-0.27, 0.0), (0.27, 0.0), (0.27, 0.15), (-0.27, 0.15)]
            outer = [(-0.31, -0.04), (0.31, -0.04), (0.31, 0.19), (-0.31, 0.19)]
            gf.frame2(outer, inner, "z", s * sz1 - s * 0.012, s * sz1 + s * 0.024, dkvarn, origin=(xw, y_(-5.0) + 0.14))
            gw.prism(inner, "z", s * sz1 - s * 0.004, s * sz1 + s * 0.012, glass, origin=(xw, y_(-5.0) + 0.14))
        gk.box((-5.15, y_(-5.0) + 0.21, s * (sz1 + 0.012)), (0.30, 0.17, 0.016), gold)         # brass louvre panel
        for k in range(5):
            gk.box((-5.15, y_(-5.0) + 0.15 + k * 0.034, s * (sz1 + 0.022)), (0.26, 0.008, 0.008), varn)

    # =============================== helm: wheel + pedestal + binnacle + instrument tower
    gwl = geo("Helm", [grey, steel, black, gold, glass, dkvarn, varn])
    yh = y_(HELM_X) + 0.02
    grating(gc, HELM_X - 0.75, HELM_X + 0.55, -1.0, 1.0, y_(HELM_X) + 0.002, pitch=0.078)
    yh += 0.045
    gwl.slab(HELM_X - 0.28, HELM_X + 0.38, -0.30, 0.30, yh, 0.07, varn)                   # varnished plinth
    gwl.revolve((HELM_X, yh + 0.07, 0), (HELM_X, yh + 0.12, 0), [(0, 0.26), (0.5, 0.25), (1.0, 0.20)], 20, steel)
    gwl.revolve((HELM_X, yh + 0.12, 0), (HELM_X, yh + 1.00, 0), [(0, 0.17), (0.35, 0.145), (0.9, 0.135), (1.0, 0.16)], 20, grey)
    gwl.cyl((HELM_X, yh + 0.98, 0), (HELM_X, yh + 1.03, 0), 0.175, 0.175, 20, steel)
    # compass dome atop the pedestal
    gwl.revolve((HELM_X + 0.02, yh + 1.03, 0), (HELM_X + 0.02, yh + 1.10, 0), [(0, 0.16), (0.7, 0.16), (1.0, 0.13)], 18, gold)
    gwl.revolve((HELM_X + 0.02, yh + 1.10, 0), (HELM_X + 0.02, yh + 1.25, 0), [(0, 0.12), (0.45, 0.115), (0.8, 0.08), (1.0, 0.02)], 18, glass)
    # wheel (R 0.64 outer rim), horizontal axis along x, helmsman aft of it
    wc = (HELM_X - 0.19, yh + 0.78, 0)
    gwl.cyl((HELM_X - 0.10, wc[1], 0), (HELM_X - 0.30, wc[1], 0), 0.06, 0.05, 12, steel)
    gwl.revolve((HELM_X - 0.16, wc[1], 0), (HELM_X - 0.26, wc[1], 0), [(0, 0.11), (0.5, 0.11), (1.0, 0.09)], 16, gold)
    gwl.torus(wc, (1, 0, 0), 0.60, 0.032, 40, 8, dkvarn)                                 # varnished rim
    gwl.torus((wc[0] + 0.02, wc[1], 0), (1, 0, 0), 0.60, 0.014, 40, 5, gold)               # brass inlay ring
    for k in range(10):
        th = 2 * math.pi * k / 10
        ca, sa = math.cos(th), math.sin(th)
        p0 = (wc[0], wc[1] + 0.09 * ca, 0.09 * sa)
        p1 = (wc[0], wc[1] + 0.60 * ca, 0.60 * sa)
        gwl.tube([p0, ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2, (p0[2] + p1[2]) / 2), p1], [(0, 0.016), (0.5, 0.011), (1.0, 0.014)], 8, steel)
        p2 = (wc[0], wc[1] + 0.76 * ca, 0.76 * sa)
        gwl.tube([p1, p2], [(0, 0.020), (0.4, 0.022), (1.0, 0.014)], 8, dkvarn)           # turned handles
        gwl.revolve(p2, (p2[0], p2[1] + 0.012 * ca, p2[2] + 0.012 * sa), [(0, 0.016), (1, 0.016)], 8, gold)
    # engine / thruster control panel on the pedestal's forward face, instrument tower
    gwl.box((HELM_X + 0.15, yh + 0.55, 0), (0.05, 0.22, 0.30), black)
    gwl.box((HELM_X + 0.16, yh + 0.62, -0.07), (0.01, 0.06, 0.06), glass)
    gwl.box((HELM_X + 0.16, yh + 0.62, 0.07), (0.01, 0.06, 0.06), glass)
    gwl.tube([(HELM_X + 0.62, yh - 0.03, 0), (HELM_X + 0.62, yh + 1.12, 0)], [(0, 0.04), (0.1, 0.03), (1.0, 0.026)], 10, steel)
    gwl.revolve((HELM_X + 0.62, yh - 0.03, 0), (HELM_X + 0.62, yh + 0.02, 0), [(0, 0.08), (1, 0.07)], 12, steel)
    gwl.box((HELM_X + 0.60, yh + 1.18, 0), (0.12, 0.24, 0.40), black)                      # instrument pod, faces aft
    for zc in (-0.10, 0.10):
        gwl.revolve((HELM_X + 0.536, yh + 1.18, zc), (HELM_X + 0.526, yh + 1.18, zc), [(0, 0.075), (1, 0.075)], 14, glass)
    gwl.cyl((HELM_X + 0.62, yh + 1.30, 0), (HELM_X + 0.62, yh + 1.55, 0), 0.01, 0.007, 6, steel)

    # =============================== winches (self-tailing drums, handle sockets) and grinder pedestals
    gwn = geo("Winches", [steel, black, gold, grey, white])

    def winch(x, z, y, r, h, n=18):
        gwn.cyl((x, y, z), (x, y + 0.03, z), r * 1.12, r * 1.08, n, black)                # deck base ring
        gwn.revolve((x, y + 0.03, z), (x, y + 0.03 + h, z),
                    [(0, r * 1.0), (0.07, r * 1.02), (0.10, r * 0.86), (0.16, r * 0.93), (0.20, r * 0.85), (0.60, r * 0.78),
                     (0.64, r * 0.88), (0.70, r * 0.82), (0.80, r * 0.92), (0.84, r * 0.98)], n, steel)
        yt = y + 0.03 + h
        gwn.revolve((x, yt - 0.16 * h, z), (x, yt, z), [(0, r * 0.96), (0.4, r * 1.04), (0.85, r * 0.98), (1.0, r * 0.74)], n, steel)  # self-tail
        gwn.cyl((x, yt, z), (x, yt + 0.012, z), r * 0.70, r * 0.68, n, steel)
        gwn.revolve((x, yt - 0.10 * h, z), (x, yt - 0.04 * h, z), [(0, r * 1.05), (1, r * 1.05)], n, black)       # self-tail jaw band
        gwn.cyl((x, yt + 0.012, z), (x, yt + 0.016, z), r * 0.26, r * 0.26, 10, black)          # handle socket
        gwn.box((x + r * 0.55, yt - 0.02, z), (r * 0.32, 0.03, 0.02), steel)                    # tailing guide

    for s in (-1, 1):
        for x, zp, r, h in ((-16.0, 1.77, 0.20, 0.32), (-12.5, 1.52, 0.21, 0.34), (-9.9, 1.66, 0.20, 0.32),
                            (-8.7, 1.66, 0.16, 0.28), (-7.5, 1.77, 0.21, 0.34), (-11.65, 2.30, 0.13, 0.22),
                            (1.7, 1.5, 0.17, 0.28), (2.3, 1.5, 0.17, 0.28), (2.9, 1.5, 0.15, 0.26), (3.5, 1.5, 0.15, 0.26)):
            z = zo(x, s * zp)
            winch(x, z, y_(x), r, h)
    # halyard winch bank on the box ahead of the mast, with stainless U-rail
    for xw in (5.0, 5.32, 5.64, 5.96, 6.28):
        winch(xw, 0.0, y_(xw) + 0.07, 0.085, 0.17, 14)
    gwn.tube([(6.55, y_(6.5) + 0.07, -0.40), (6.55, y_(6.5) + 0.18, -0.40), (6.55, y_(6.5) + 0.18, 0.40), (6.55, y_(6.5) + 0.07, 0.40)],
             0.014, 8, steel)
    # grinder pedestals in the aft cockpit (mainsheet / backstay), twin cranks
    for s in (-1, 1):
        px, pz = -14.0, s * 0.64
        yb2 = y_(px) + 0.03
        gwn.revolve((px, yb2, pz), (px, yb2 + 0.82, pz), [(0, 0.20), (0.07, 0.16), (1.0, 0.145)], 16, grey)
        gwn.cyl((px, yb2, pz), (px, yb2 + 0.03, pz), 0.22, 0.22, 16, steel)
        winch(px, pz, yb2 + 0.82, 0.17, 0.2)
        for sg in (-1, 1):
            gwn.cyl((px, yb2 + 0.94, pz), (px + sg * 0.32, yb2 + 0.94, pz), 0.014, 0.014, 6, steel)
            gwn.cyl((px + sg * 0.32, yb2 + 0.94, pz), (px + sg * 0.32, yb2 + 1.07, pz), 0.02, 0.02, 7, black)

    # =============================== traveller (plan: bar at x -15.7) + mainsheet gear
    gt = geo("Traveller", [steel, black, galv, varn])
    TX = TRAVELLER_X
    thw = dhw(TX) - 0.30
    gt.slab(TX - 0.09, TX + 0.09, -thw, thw, y_(TX), 0.012, varn)
    gt.tube([(TX, y_(TX) + 0.06, -thw), (TX, y_(TX) + 0.06, thw)], 0.028, 10, steel)
    for k in range(7):
        zc = -thw + 2 * thw * k / 6
        gt.box((TX, y_(TX) + 0.02, zc), (0.12, 0.04, 0.06), steel)
    for s in (-1, 1):
        gt.box((TX, y_(TX) + 0.10, s * thw), (0.16, 0.14, 0.07), black)                     # end stop / control block
        gt.box((TX, y_(TX) + 0.075, s * (thw - 0.55)), (0.14, 0.09, 0.12), black)           # control-line block
    for zc in (-0.35, 0.35):                                                               # two cars with sheave blocks
        gt.box((TX, y_(TX) + 0.105, zc), (0.22, 0.09, 0.22), galv)
        gt.revolve((TX, y_(TX) + 0.15, zc), (TX, y_(TX) + 0.28, zc), [(0, 0.05), (0.2, 0.04), (1, 0.035)], 10, black)
        gt.tube([(TX - 0.05, y_(TX) + 0.28, zc), (TX - 0.05, y_(TX) + 0.35, zc), (TX + 0.05, y_(TX) + 0.35, zc), (TX + 0.05, y_(TX) + 0.28, zc)], 0.012, 6, steel)

    # =============================== genoa / staysail sheet tracks (plan: 2 per side, x 1.2..3.9, z 2.06 and 2.35)
    gtk = geo("Tracks", [steel, black])
    for s in (-1, 1):
        for zt in (2.06, 2.35):
            z = s * zt
            gtk.slab(1.2, 3.9, z - 0.022, z + 0.022, y_(2.5), 0.014, steel)
            gtk.slab(1.2, 3.9, z - 0.008, z + 0.008, y_(2.5) + 0.014, 0.006, black)
            for xe in (1.2, 3.9):
                gtk.slab(xe - 0.03, xe + 0.03, z - 0.04, z + 0.04, y_(xe) + 0.0, 0.034, black)
            for k in range(8):
                xs_ = 1.4 + k * 0.33
                gtk.slab(xs_ - 0.012, xs_ + 0.012, z - 0.026, z + 0.026, y_(xs_) + 0.020, 0.004, steel)
        gtk.box((2.8, y_(2.8) + 0.07, s * 2.06), (0.20, 0.10, 0.09), black)
        gtk.tube([(2.78, y_(2.8) + 0.12, s * 2.06), (2.78, y_(2.8) + 0.17, s * 2.06), (2.90, y_(2.8) + 0.17, s * 2.06), (2.90, y_(2.8) + 0.12, s * 2.06)], 0.012, 6, steel)

    # =============================== mooring cleats, chocks and scuppers on the bulwark
    gcl = geo("Cleats", [steel, black])

    def cleat(x, z, yb, L, yaw=0.0):
        cs, sn = math.cos(yaw), math.sin(yaw)

        def P3(dx, dy, dz=0.0):
            return (x + dx * cs - dz * sn, yb + dy, z + dx * sn + dz * cs)
        gcl.box(P3(0, 0.012, 0), (L * 0.62, 0.024, 0.095), steel, yaw)                     # base plate
        gcl.tube([P3(-0.05, 0.02), P3(-0.05, 0.075), P3(0.0, 0.085), P3(0.05, 0.075), P3(0.05, 0.02)], 0.024, 8, steel)
        for sg in (-1, 1):                                                                 # horns, swaged ends
            gcl.tube([P3(sg * 0.02, 0.085), P3(sg * L * 0.25, 0.092), P3(sg * L * 0.46, 0.082)], [(0, 0.020), (0.5, 0.026), (1.0, 0.014)], 8, steel)
            gcl.cyl(P3(sg * L * 0.30, 0.0), P3(sg * L * 0.30, 0.026), 0.012, 0.012, 6, black)

    for x in (-19.0, -14.4, -10.6, -1.8, 5.4, 9.4, 13.3, 17.3):
        for s in (-1, 1):
            z = s * (dhw(x) - 0.30)
            slope = math.atan2(s * (dhw(x + 0.5) - dhw(x - 0.5)), 1.0)
            cleat(x, z, y_(x), 0.40, slope)
    for x in (-19.8, -13.4, -6.2, 0.5, 6.8, 12.2, 16.8, 19.0):    # panama chocks on the cap rail
        for s in (-1, 1):
            z = s * (dhw(x) - 0.09)
            yc = y_(x) + BULWARK_H + 0.05
            ang = math.atan2(s * (dhw(x + 0.5) - dhw(x - 0.5)), 1.0)
            o = [(0.20 * math.cos(2 * math.pi * k / 14), 0.075 * math.sin(2 * math.pi * k / 14)) for k in range(14)]
            i_ = [(0.14 * math.cos(2 * math.pi * k / 14), 0.042 * math.sin(2 * math.pi * k / 14)) for k in range(14)]
            gcl.frame2([(x + u * math.cos(ang) - v * math.sin(ang), z + u * math.sin(ang) + v * math.cos(ang)) for u, v in o],
                       [(x + u * math.cos(ang) - v * math.sin(ang), z + u * math.sin(ang) + v * math.cos(ang)) for u, v in i_], "y",
                       yc, yc + 0.03, steel)
            gcl.prism([(x + u * math.cos(ang) - v * math.sin(ang), z + u * math.sin(ang) + v * math.cos(ang)) for u, v in i_], "y", yc, yc + 0.012, black)
    # scupper / freeing-port frames on the bulwark's inner face
    gsc = geo("Scuppers", [steel, black])
    for x in (-17.5, -12.8, -8.4, -4.2, 0.7, 5.0, 9.2, 13.6):
        for s in (-1, 1):
            z = s * (dhw(x) - 0.082)
            yb2 = y_(x) + 0.035
            gsc.box((x, yb2 + 0.04, z), (0.34, 0.08, 0.012), black)
            for dx_ in (-0.185, 0.185):
                gsc.box((x + dx_, yb2 + 0.04, z), (0.026, 0.09, 0.016), steel)
            for dy_ in (-0.005, 0.085):
                gsc.box((x, yb2 + dy_, z), (0.40, 0.022, 0.016), steel)

    # =============================== windlass, chain pipes, bow fittings
    gwd = geo("Windlass", [steel, black, galv, grey, gold])
    WLX = 15.0
    yb2 = y_(WLX)
    gwd.slab(WLX - 0.30, WLX + 0.30, -0.50, 0.50, yb2, 0.06, grey)                                  # bedplate
    gwd.slab(WLX - 0.22, WLX + 0.22, -0.30, 0.30, yb2 + 0.06, 0.20, galv)                            # gearbox casing
    gwd.slab(WLX - 0.18, WLX + 0.18, -0.26, 0.26, yb2 + 0.26, 0.03, galv)
    gwd.cyl((WLX, yb2 + 0.20, -0.48), (WLX, yb2 + 0.20, 0.48), 0.045, 0.045, 12, steel)             # main shaft
    for s in (-1, 1):
        # gypsy (chain wheel) with pockets, brake band, warping drum, end cap
        gwd.revolve((WLX, yb2 + 0.20, s * 0.17), (WLX, yb2 + 0.20, s * 0.30),
                    [(0, 0.17), (0.12, 0.19), (0.25, 0.19), (0.3, 0.13), (0.7, 0.13), (0.75, 0.19), (0.88, 0.19), (1.0, 0.17)], 10, steel)
        gwd.cyl((WLX, yb2 + 0.20, s * 0.14), (WLX, yb2 + 0.20, s * 0.17), 0.165, 0.165, 18, black)    # brake band
        gwd.revolve((WLX, yb2 + 0.20, s * 0.31), (WLX, yb2 + 0.20, s * 0.47),
                    [(0, 0.115), (0.1, 0.13), (0.25, 0.11), (0.75, 0.11), (0.9, 0.13), (1.0, 0.10)], 18, steel)   # warping head
        gwd.cyl((WLX, yb2 + 0.20, s * 0.47), (WLX, yb2 + 0.20, s * 0.50), 0.05, 0.05, 10, gold)
        gwd.cyl((WLX - 0.12, yb2 + 0.30, s * 0.235), (WLX - 0.12, yb2 + 0.46, s * 0.235), 0.012, 0.012, 6, steel)   # brake screw
        gwd.cyl((WLX - 0.12, yb2 + 0.46, s * 0.235 - 0.05), (WLX - 0.12, yb2 + 0.46, s * 0.235 + 0.05), 0.014, 0.014, 6, black)
    gwd.slab(WLX - 0.52, WLX - 0.30, -0.14, 0.14, yb2 + 0.04, 0.17, black)                             # motor housing
    # deck pipes (chain) and bow roller
    for xp, rp in ((13.7, 0.07), (19.2, 0.08)):
        gwd.revolve((xp, y_(xp), 0), (xp, y_(xp) + 0.012, 0), [(0, rp * 2.0), (1, rp * 2.0)], 14, steel)
        gwd.cyl((xp, y_(xp) + 0.012, 0), (xp, y_(xp) + 0.014, 0), rp * 1.4, rp * 1.4, 12, black)

    gb = geo("BowFittings", [steel, carbon, black, grey, white, yellow])
    xb = P.X_BOW
    # stem head: socket, bow roller and cleats on the yellow stem plate
    gb.box((xb - 0.45, y_(xb - 0.45) + 0.04, 0), (0.7, 0.08, 0.24), grey)
    gb.box((xb - 0.55, y_(xb - 0.55) + 0.16, 0), (0.16, 0.22, 0.10), steel)
    gb.cyl((xb - 0.55, y_(xb - 0.55) + 0.14, -0.07), (xb - 0.55, y_(xb - 0.55) + 0.14, 0.07), 0.045, 0.045, 10, steel)
    gb.box((xb - 1.05, y_(xb - 1.05) + 0.025, 0), (0.50, 0.03, 0.22), steel)
    gb.cyl((xb - 1.05, y_(xb - 1.05) + 0.07, -0.09), (xb - 1.05, y_(xb - 1.05) + 0.07, 0.09), 0.04, 0.04, 10, steel)   # bow roller
    for s in (-1, 1):
        gb.box((xb - 1.05, y_(xb - 1.05) + 0.09, s * 0.11), (0.28, 0.12, 0.016), steel)
    # sprit mount block (the carbon sprit itself is the rig agent's Rig_Bowsprit)
    gb.box((xb + 0.02, y_(xb) + 0.24, 0), (0.18, 0.10, 0.10), carbon)
    gb.box((xb + 1.1, y_(xb) + 0.46, 0), (0.12, 0.14, 0.04), steel)
    # furler drum + tack tang
    gb.box((17.8, y_(17.8) + 0.04, 0), (0.55, 0.08, 0.32), steel)
    gb.revolve((17.8, y_(17.8) + 0.08, 0), (17.8, y_(17.8) + 0.42, 0), [(0, 0.17), (0.1, 0.19), (0.2, 0.15), (0.8, 0.15), (0.9, 0.19), (1, 0.17)], 16, black)
    gb.cyl((17.8, y_(17.8) + 0.42, 0), (17.8, y_(17.8) + 0.62, 0), 0.04, 0.04, 8, steel)
    # forestay deck fitting (plan: x ~12.3), toggle and pin
    gb.box((FORESTAY_X, y_(FORESTAY_X) + 0.04, 0), (0.5, 0.08, 0.3), steel)
    gb.box((FORESTAY_X, y_(FORESTAY_X) + 0.20, 0), (0.06, 0.28, 0.14), steel)
    gb.cyl((FORESTAY_X, y_(FORESTAY_X) + 0.27, -0.09), (FORESTAY_X, y_(FORESTAY_X) + 0.27, 0.09), 0.03, 0.03, 10, steel)
    # navigation lights on the bulwark cap
    for s, c in ((-1, (0.9, 0.05, 0.05)), (1, (0.05, 0.8, 0.15))):
        m = _mat(cad, bpy, "Deck_NavLight_%s" % ("Port" if s < 0 else "Stbd"), c, 0.2)
        x = 15.8
        yl = y_(x) + BULWARK_H + 0.04
        gb.cyl((x, yl, s * (dhw(x) - 0.07)), (x, yl + 0.012, s * (dhw(x) - 0.07)), 0.06, 0.06, 12, steel)
        gb.revolve((x, yl + 0.012, s * (dhw(x) - 0.07)), (x, yl + 0.085, s * (dhw(x) - 0.07)), [(0, 0.045), (0.7, 0.045), (1.0, 0.025)], 12, m)
    pts["headstayDeck"] = (17.8, y_(17.8) + 0.62, 0.0)
    pts["bowspritTip"] = (xb + 1.25, y_(xb) + 0.36, 0.0)
    pts["forestayDeck"] = (FORESTAY_X, y_(FORESTAY_X) + 0.27, 0.0)

    # =============================== cowl ventilators (swan-neck stainless, mouths forward)
    gd = geo("Vents", [steel, black, white])

    def cowl(x, z, y, ysc=1.0):
        gd.revolve((x, y, z), (x, y + 0.06, z), [(0, 0.10), (0.6, 0.085), (1, 0.07)], 14, steel)
        path = [(x, y + 0.05, z), (x, y + 0.30 * ysc, z)]
        R = 0.11
        for k in range(1, 7):
            a = math.pi / 2 * k / 6
            path.append((x + R * (1 - math.cos(a)), y + 0.30 * ysc + R * math.sin(a), z))
        path.append((x + R + 0.07, y + 0.30 * ysc + R, z))
        gd.tube(path, [(0, 0.042), (0.8, 0.045), (0.9, 0.06), (1.0, 0.105)], 12, steel)
        gd.cyl((x + R + 0.065, y + 0.30 * ysc + R, z), (x + R + 0.058, y + 0.30 * ysc + R, z), 0.088, 0.088, 12, black)

    for s in (-1, 1):
        for xc in (-6.55, -3.65):
            cowl(xc, s * 1.62, y_(xc) + 0.43)
        cowl(-9.35, s * 1.0, y_(-9.35) - 0.03 + 0.0)
        cowl(-0.20, s * 1.18, y_(-0.20) - 0.03 + 0.0)
    # =============================== deck prisms (bronze ring, glass dome)
    gl = geo("Lights", [glass, gold])
    for x, z in ((-7.9, 1.15), (-2.8, 2.0), (0.4, 2.4), (4.4, 1.15), (8.0, 0.9), (10.0, 1.3), (-17.0, 0.0)):
        for s in ((-1, 1) if z != 0.0 else (1,)):
            zz = zo(x, s * z)
            if abs(zz) > dhw(x) - 0.3:
                continue
            yb2 = y_(x)
            gl.revolve((x, yb2, zz), (x, yb2 + 0.014, zz), [(0, 0.085), (1, 0.08)], 14, gold)
            gl.revolve((x, yb2 + 0.014, zz), (x, yb2 + 0.034, zz), [(0, 0.055), (0.6, 0.05), (1, 0.025)], 14, glass)
    # =============================== chainplates (shroud / runner / backstay), strap + toggle
    gp = geo("Chainplates", [steel])
    cps = [(2.2, dhw(2.2) - 0.28), (3.0, dhw(3.0) - 0.28), (3.7, dhw(3.7) - 0.28), (5.0, dhw(5.0) - 0.28),
           (-9.2, dhw(-9.2) - 0.30), (-4.6, dhw(-4.6) - 0.28)]
    for x, z in cps:
        for s in (-1, 1):
            yb2 = y_(x)
            gp.box((x, yb2 + 0.012, s * z), (0.20, 0.024, 0.10), steel)                   # backing plate
            gp.box((x, yb2 + 0.10, s * z), (0.03, 0.16, 0.12), steel)                     # strap
            gp.cyl((x, yb2 + 0.15, s * z - 0.07), (x, yb2 + 0.15, s * z + 0.07), 0.026, 0.026, 8, steel)
            pts["chainplate_%0.1f_%s" % (x, "S" if s > 0 else "P")] = (x, yb2 + 0.15, s * z)
    BSX = P.X_STERN + 1.2
    gp.box((BSX, y_(BSX) + 0.012, 0), (0.30, 0.024, 0.14), steel)
    gp.box((BSX, y_(BSX) + 0.08, 0), (0.04, 0.12, 0.12), steel)
    gp.cyl((BSX, y_(BSX) + 0.11, -0.065), (BSX, y_(BSX) + 0.11, 0.065), 0.028, 0.028, 8, steel)
    pts["backstayDeck"] = (BSX, y_(BSX) + 0.11, 0.0)

    # =============================== stern: flagstaff, lifebuoys, stern cleat, emergency tiller socket
    gs = geo("SternGear", [dkvarn, steel, orange, white, gold, black])
    fxs = P.X_STERN + 0.55
    base = (fxs, y_(fxs), 0.0)
    gs.revolve(base, (base[0], base[1] + 0.07, 0), [(0, 0.07), (0.6, 0.06), (1, 0.05)], 12, steel)
    rake = math.radians(16)
    top = (fxs - 1.75 * math.sin(rake), base[1] + 0.07 + 1.75 * math.cos(rake), 0.0)
    gs.tube([(fxs, base[1] + 0.05, 0), top], [(0, 0.034), (1.0, 0.018)], 10, dkvarn)
    gs.revolve(top, (top[0] - 0.02, top[1] + 0.05, 0), [(0, 0.026), (0.5, 0.032), (1, 0.01)], 10, gold)
    for s in (-1, 1):
        xl, zl = -17.2, s * 0.68
        yl = y_(xl) + 0.012
        gs.torus((xl, yl + 0.04, zl), (0, 1, 0), 0.27, 0.05, 28, 8, orange)
        for th in (0.0, math.pi / 2, math.pi, 3 * math.pi / 2):
            gs.box((xl + 0.27 * math.cos(th), yl + 0.04, zl + 0.27 * math.sin(th)), (0.09, 0.103, 0.09), white, -th)
        for dz in (-0.33, 0.33):
            gs.box((xl, yl - 0.004, zl + dz), (0.20, 0.024, 0.05), steel)
            gs.box((xl, yl + 0.04, zl + dz * 0.96), (0.026, 0.07, 0.026), steel)
    gs.revolve((-18.0, y_(-18.0), 0), (-18.0, y_(-18.0) + 0.014, 0), [(0, 0.075), (1, 0.075)], 14, steel)      # emergency tiller deck plate
    gs.cyl((-18.0, y_(-18.0) + 0.014, 0), (-18.0, y_(-18.0) + 0.017, 0), 0.05, 0.05, 12, black)
    for s in (-1, 1):
        cleat(-20.2, s * (dhw(-20.2) - 0.22), y_(-20.2), 0.36)
    # =============================== mast partners and boot
    gm = geo("MastPartners", [grey, white, steel, black])
    mx = P.MAST_X
    def oval(a_, b_, y, n=28):
        return [(mx + a_ * math.cos(2 * math.pi * k / n), y, b_ * math.sin(2 * math.pi * k / n)) for k in range(n)]
    y0m = y_(mx)
    gm.loft([oval(0.62, 0.42, y0m), oval(0.62, 0.42, y0m + 0.03), oval(0.56, 0.36, y0m + 0.07)], grey)
    gm.loft([oval(0.50, 0.30, y0m + 0.07), oval(0.48, 0.29, y0m + 0.30), oval(0.46, 0.28, y0m + 0.33)], white)
    gm.loft([oval(0.52, 0.32, y0m + 0.30), oval(0.52, 0.32, y0m + 0.36), oval(0.47, 0.285, y0m + 0.37)], black)
    for k in range(8):                                                                    # wedge-ring bolts
        th = 2 * math.pi * k / 8
        gm.cyl((mx + 0.59 * math.cos(th), y_(mx) + 0.05, 0.39 * math.sin(th)), (mx + 0.59 * math.cos(th), y_(mx) + 0.065, 0.39 * math.sin(th)), 0.018, 0.018, 6, steel)
    # padeyes / deck blocks seen in the plan (small rings on backing plates)
    gpe = geo("PadEyes", [steel])
    for x, z in ((0.6, 2.4), (-2.7, 2.1), (4.1, 1.15), (-15.0, 0.0), (9.0, 1.9), (-11.3, 1.2)):
        for s in ((-1, 1) if z != 0.0 else (1,)):
            zz = zo(x, s * z) if abs(z) > 1.45 else s * z
            yb2 = y_(x)
            gpe.cyl((x, yb2, zz), (x, yb2 + 0.012, zz), 0.045, 0.045, 10, steel)
            gpe.torus((x, yb2 + 0.04, zz), (1, 0, 0), 0.026, 0.007, 12, 6, steel)
            gpe.cyl((x, yb2 + 0.012, zz), (x, yb2 + 0.034, zz), 0.012, 0.012, 6, steel)

    # =============================== finish
    total = 0
    for name, g in objs.items():
        tris[name] = g.finish(col, cad, bpy)
        total += tris[name]
    pts["_tris"] = total
    pts["_tris_by_object"] = tris
    pts["_layout"] = {"aft_house": AFT_HOUSE, "fwd_house": FWD_HOUSE, "helm_x": HELM_X, "cockpit_aft": CK_AFT, "cockpit_mid": CK_MID,
                      "mid_hw": MID_HW, "aft_hw": AFT_HW, "sidebox": SIDEBOX, "traveller_x": TRAVELLER_X}
    pts["_estimates"] = ("x/z positions measured from the Hoek J8 plan (21.69 px/m, +-0.15 m); heights, house heights, winch sizes, halyard "
                         "winch bank, hatch lid details, cowl positions and the foredeck hatch trapezoids are ESTIMATED from photos")
    return pts
