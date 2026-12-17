"""18ft Skiff wings (racks), wing netting, spray skirts, footloops, chainplates.

Usage: blender -b <in.blend> -P edit_wings.py -- <out.blend>
Idempotent: deletes OWNED objects, rebuilds, saves. Frame: +X bow, +Y port, Z=0 waterline, metres.
Wing heights/positions are fitted by BVH raycasts against object `Hull` (gunwale sampled every ~0.25 m).

Each wing is a rack of round carbon tubes (photos: Andoo bow-on, Yandoo, Appliances Online, sb2022 0004/0010/0063/0104):
  elliptical outer top rail + outer bottom rail, two end posts, side diagonal, a swept forward tube from the
  front of the outer rail to the gunwale, fore/mid/aft rungs gunwale -> top rail, lower rungs hull side ->
  bottom rail, main diagonal struts, gunwale tube following the deck edge. Net sheets (alpha texture) on the top
  deck between crossbars, opaque dark spray skirt (Mat_Wing_Skirt) from gunwale down to the bottom rail,
  webbing footloops near the outer rail.
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

OWNED = ("Wings", "WingTramps", "WingSkirt", "WingFootloops", "Chainplates")

# ---- parameters (metres) ----
Y_OUT_F, Y_OUT_A = 2.075, 2.092      # outer tube centreline; + 0.0275 ellipse half-width < 2.125
R_MAIN, R_SEC, R_THIN = 0.0225, 0.0175, 0.0140   # 45/35/28 mm diameter round tubes
ELL_RAIL = (0.0275, 0.020)           # outer top rail 55 x 40 mm (horizontal x vertical), rules allow elliptical
X_FRONT, X_AFT = 0.28, -2.70         # inboard (gunwale) attachment of front and aft rungs
X_TIP_F, X_TIP_A = 0.36, -2.73       # outer rail ends
SWEEP_DX = 1.20                      # forward diagonal meets the gunwale this far forward of the front crossbar
TOP_RISE_F, TOP_RISE_A = 0.26, 0.29  # outer top rail height above gunwale
BOX_DEPTH = 0.20                     # bottom rail below top rail
STATION_STEP = 0.25                  # gunwale sampling
NET_SAG = 0.02
NET_TILE_M = 2.0                     # one texture tile covers this many metres
CHAINPLATE_Y = 0.905                 # 1.81 m apart
SIDES = 12
SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
TEX_DIR = os.path.join(SCRIPT_DIR, "textures")
NET_TEX = "tex_18ft-skiff_wingnet_basecolor.png"


def args_out():
    a = sys.argv
    return a[a.index("--") + 1] if "--" in a else None


# ---------------------------------------------------------------- hull queries
class HullProbe:
    def __init__(self):
        h = bpy.data.objects["Hull"]
        dg = bpy.context.evaluated_depsgraph_get()
        self.bvh = BVHTree.FromObject(h, dg)
        self.cache = {}

    def gunwale(self, x):
        """(y_edge, z_top) of the deck edge at station x on the +Y side."""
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
        if res is None:
            res = (0.8, 0.40)
        self.cache[k] = res
        return res

    def knuckle_z(self, x, zmax):
        """z of the widest point of the hull side below zmax at station x (the topsides knuckle)."""
        best, bz = -1.0, zmax - 0.2
        z = 0.0
        while z < zmax:
            hit = self.bvh.ray_cast(Vector((x, 3.0, z)), Vector((0, -1, 0)), 6.0)
            if hit[0] is not None and hit[0].y > best + 1e-4:
                best, bz = hit[0].y, z
            z += 0.01
        return bz

    def side_y(self, x, z, fallback):
        hit = self.bvh.ray_cast(Vector((x, 3.0, z)), Vector((0, -1, 0)), 6.0)
        return hit[0].y if hit[0] is not None else fallback


# ---------------------------------------------------------------- geometry helpers
class Builder:
    def __init__(self):
        self.verts, self.faces, self.uvs = [], [], []

    def _vert(self, p, uv=(0.0, 0.0)):
        self.verts.append(Vector(p))
        self.uvs.append(uv)
        return len(self.verts) - 1

    def tube(self, a, b, r, sides=SIDES, r2=None, ell=None):
        """Round tube a->b. ell=(horizontal, vertical) half-axes gives an elliptical section."""
        a, b = Vector(a), Vector(b)
        ax = b - a
        if ax.length < 1e-6:
            return
        ax.normalize()
        ref = Vector((0, 0, 1)) if abs(ax.z) < 0.95 else Vector((1, 0, 0))
        u = ax.cross(ref).normalized()   # horizontal-ish
        v = ax.cross(u).normalized()     # vertical-ish
        ru, rv = (ell if ell else (r, r))
        k2 = 1.0 if r2 is None else r2 / r
        base = len(self.verts)
        for p, k in ((a, 1.0), (b, k2)):
            for i in range(sides):
                t = 2 * math.pi * i / sides
                self._vert(p + (u * (math.cos(t) * ru) + v * (math.sin(t) * rv)) * k)
        for i in range(sides):
            j = (i + 1) % sides
            self.faces.append((base + i, base + j, base + sides + j, base + sides + i))
        self.faces.append(tuple(base + i for i in reversed(range(sides))))
        self.faces.append(tuple(base + sides + i for i in range(sides)))

    def grid(self, rows, uvrows):
        """Quad sheet from rows[i][j] points with matching uv, double sided (two layers share no verts)."""
        for flip in (False, True):
            idx = []
            for pr, ur in zip(rows, uvrows):
                idx.append([self._vert(p, uv) for p, uv in zip(pr, ur)])
            for i in range(len(idx) - 1):
                for j in range(len(idx[0]) - 1):
                    q = (idx[i][j], idx[i + 1][j], idx[i + 1][j + 1], idx[i][j + 1])
                    self.faces.append(tuple(reversed(q)) if flip else q)

    def to_object(self, name, mat, collection, smooth=True):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(v) for v in self.verts], [], self.faces)
        me.update()
        uv = me.uv_layers.new(name="UVMap")
        for li, loop in enumerate(me.loops):
            uv.data[li].uv = self.uvs[loop.vertex_index]
        for p in me.polygons:
            p.use_smooth = smooth
        obj = bpy.data.objects.new(name, me)
        collection.objects.link(obj)
        if mat is not None:
            me.materials.append(mat)
        return obj


def lerp(a, b, t):
    return a + (b - a) * t


# ---------------------------------------------------------------- materials / texture
def make_net_texture():
    path = os.path.join(TEX_DIR, NET_TEX)
    if not os.path.exists(path):
        import numpy as np
        os.makedirs(TEX_DIR, exist_ok=True)
        n, P = 512, 16                    # 32 diamonds per 2 m tile (~6 cm along strand, ~4.4 cm across)
        y, x = np.mgrid[0:n, 0:n]
        d1 = (x + y) % P
        d2 = (x - y) % P
        w = 1.6
        on = (np.minimum(d1, P - d1) < w) | (np.minimum(d2, P - d2) < w)
        img = np.zeros((n, n, 4), dtype=np.float32)
        img[..., :3] = 0.05
        img[..., 3] = on.astype(np.float32)
        im = bpy.data.images.new("tmp_wingnet", n, n, alpha=True)
        im.pixels.foreach_set(np.flipud(img).ravel())
        im.filepath_raw = path
        im.file_format = "PNG"
        im.save()
        bpy.data.images.remove(im)
    for im in list(bpy.data.images):
        if im.name == NET_TEX:
            bpy.data.images.remove(im)
    im = bpy.data.images.load(path)
    im.name = NET_TEX
    return im


def fresh_mat(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    m.node_tree.nodes.clear()
    out = m.node_tree.nodes.new("ShaderNodeOutputMaterial")
    bsdf = m.node_tree.nodes.new("ShaderNodeBsdfPrincipled")
    m.node_tree.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return m, bsdf


def setup_materials():
    carbon = bpy.data.materials.get("Mat_Carbon") or bpy.data.materials.new("Mat_Carbon")
    skirt, b = fresh_mat("Mat_Wing_Skirt")
    b.inputs["Base Color"].default_value = (0.08, 0.08, 0.08, 1)
    b.inputs["Roughness"].default_value = 0.8
    skirt.diffuse_color = (0.08, 0.08, 0.08, 1)
    net, b = fresh_mat("Mat_Wing_Mesh")
    nt = net.node_tree
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = make_net_texture()
    tex.interpolation = "Linear"
    rnd = nt.nodes.new("ShaderNodeMath")
    rnd.operation = "ROUND"
    nt.links.new(tex.outputs["Color"], b.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], rnd.inputs[0])
    nt.links.new(rnd.outputs["Value"], b.inputs["Alpha"])
    b.inputs["Roughness"].default_value = 0.7
    try:
        net.surface_render_method = "DITHERED"
    except Exception:
        pass
    try:
        net.blend_method = "CLIP"
    except Exception:
        pass
    foot = bpy.data.materials.get("Mat_Footstrap") or fresh_mat("Mat_Footstrap")[0]
    return carbon, net, skirt, foot


# ---------------------------------------------------------------- main build
def build(probe, tubes, net, skirt, foot, plates):
    nst = int(round((X_FRONT - X_AFT) / STATION_STEP))
    xs = [lerp(X_FRONT, X_AFT, i / nst) for i in range(nst + 1)]    # front -> aft
    rung_idx = sorted(set([0, int(round(nst * 0.33)), int(round(nst * 0.66)), nst]))
    ntiles = lambda m: m / NET_TILE_M

    for s in (1, -1):
        def S(p):
            return Vector((p[0], s * p[1], p[2]))

        def inner(x, lift=0.012):
            ye, zt = probe.gunwale(x)
            return S((x, ye - 0.005, zt + lift))

        def low(x, drop=0.17):
            ye, zt = probe.gunwale(x)
            z = zt - drop
            return S((x, probe.side_y(x, z, ye - 0.08) + 0.004, z))

        def tt_of(x):
            return min(max((X_TIP_F - x) / (X_TIP_F - X_TIP_A), 0.0), 1.0)

        def top_out(x):
            t = tt_of(x)
            ye, zt = probe.gunwale(x)
            return S((x, lerp(Y_OUT_F, Y_OUT_A, t), zt + lerp(TOP_RISE_F, TOP_RISE_A, t)))

        def bot_out(x):
            p = top_out(x)
            p.z -= BOX_DEPTH
            return p

        TF, TA = top_out(X_TIP_F), top_out(X_TIP_A)
        tubes.tube(TF, TA, R_MAIN, sides=16, ell=ELL_RAIL)      # elliptical outer rail (plane edge)
        tubes.tube(TF, TF + Vector((0.12, 0, 0.01)), R_MAIN * 0.8, r2=R_MAIN * 0.35)   # forward tip

        # long forward diagonal: front of outer rail -> gunwale well forward (stays in the rack plane)
        xs_fwd = X_FRONT + SWEEP_DX
        sw_in = inner(xs_fwd, 0.015)
        tubes.tube(TF, sw_in, R_SEC)

        # crossbars, all in the rack plane: front, aft, one thin mid
        mid_idx = (int(round(nst / 3)), int(round(2 * nst / 3)))
        for i in (0,) + mid_idx + (nst,):
            x = xs[i]
            tubes.tube(inner(x), TF.lerp(TA, tt_of(x)), R_SEC if i in (0, nst) else R_THIN)

        # gunwale tube on the deck edge, front crossbar forward to the diagonal's root
        fwd = [X_FRONT + STATION_STEP * k for k in range(1, int((xs_fwd - X_FRONT) / STATION_STEP) + 1)]
        gx = xs + [] if False else list(reversed(fwd)) + xs
        gx = sorted(set(gx + [xs_fwd]), reverse=True)
        for xa, xb in zip(gx[:-1], gx[1:]):
            tubes.tube(inner(xa, 0.004), inner(xb, 0.004), R_SEC)

        # support underneath: 4 long thin struts fanning from low on the hull (0.10 m above knuckle) to the rail
        for i, off in zip((0,) + mid_idx + (nst,), (0.20, 0.07, -0.07, -0.20)):
            x = xs[i]
            ye, zt = probe.gunwale(x)
            xl = x + off
            ye2, zt2 = probe.gunwale(xl)
            zl = min(probe.knuckle_z(xl, zt2) + 0.10, zt2 - 0.22)
            lp = S((xl, probe.side_y(xl, zl, ye2 - 0.08) + 0.004, zl))
            tubes.tube(lp, TF.lerp(TA, tt_of(x)), R_THIN)

        # ---- netting: ONE sheet filling the plane between front and aft crossbars, tiled UV
        NB = 4
        rows, uvrows = [], []
        for i in range(nst + 1):
            x = xs[i]
            ip = inner(x, 0.0)
            tp = TF.lerp(TA, tt_of(x))
            wd = (tp - ip).length
            r, ur = [], []
            for j in range(NB + 1):
                bb = j / NB
                p = ip.lerp(tp, bb)
                p.z -= NET_SAG * 4 * bb * (1 - bb)
                r.append(p)
                ur.append((ntiles(x), ntiles(bb * wd)))
            rows.append(r)
            uvrows.append(ur)
        net.grid(rows, uvrows)

        # ---- footloops (webbing arches) across the top deck near the outer rail
        for fi in (0.2, 0.4, 0.6, 0.8):
            x = lerp(X_FRONT, X_AFT, fi)
            ip = inner(x, 0.0)
            tp = TF.lerp(TA, tt_of(x))
            pts = []
            for q in range(9):
                a = q / 8
                b = lerp(0.70, 0.86, a)
                p = ip.lerp(tp, b)
                p.z += 0.015 + 0.055 * math.sin(math.pi * a)
                pts.append(p)
            for p, q in zip(pts[:-1], pts[1:]):
                foot.tube(p, q, 0.008, sides=6)

        # ---- chainplate on the front rung
        ip = inner(X_FRONT)
        end = TF.lerp(TA, tt_of(X_FRONT))
        dirv = end - ip
        t = (CHAINPLATE_Y - abs(ip.y)) / max(1e-6, abs(dirv.y))
        cp = ip + dirv * min(max(t, 0.0), 1.0)
        plates.tube(cp + Vector((0, 0, R_SEC * 0.5)), cp + Vector((0, 0, R_SEC + 0.045)), 0.009, sides=8)
        plates.tube(cp + Vector((0, 0, R_SEC + 0.035)), cp + Vector((0, 0, R_SEC + 0.045)), 0.017, sides=10)
        plates.tube(cp - Vector((0.025, 0, 0)), cp + Vector((0.025, 0, 0)), R_SEC * 1.1)


def main():
    out = args_out()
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
    carbon, net_mat, skirt_mat, foot_mat = setup_materials()

    probe = HullProbe()
    tubes, net, skirt, foot, plates = Builder(), Builder(), Builder(), Builder(), Builder()
    build(probe, tubes, net, skirt, foot, plates)
    o1 = tubes.to_object("Wings", carbon, wcol)
    o2 = net.to_object("WingTramps", net_mat, wcol, smooth=False)
    o5 = foot.to_object("WingFootloops", foot_mat, wcol)
    o3 = plates.to_object("Chainplates", carbon, hcol)
    objs = (o1, o2, o3, o5)
    tris = sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)
    ys = [abs(v.co.y) for v in o1.data.vertices]
    cps = [v.co.y for v in o3.data.vertices]
    print(f"WINGS tris={tris} net tris={sum(len(p.vertices)-2 for p in o2.data.polygons)} "
          f"max|y|={max(ys):.4f} chainplate extent={max(cps)-min(cps):.3f}")
    if out:
        bpy.ops.wm.save_as_mainfile(filepath=out)


main()
