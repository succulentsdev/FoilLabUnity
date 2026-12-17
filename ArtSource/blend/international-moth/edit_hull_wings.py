# Idempotent master edit: lofted slab-sided Moth hull (spoon bow, flat run,
# vertical transom) + high-dihedral wing racks, tramps, straps, shrouds.
# Shape source: Grant's 4 reference photos, 2026-12-16 (Exocet/Mach2-era hulls).
# Usage: blender -b <master.blend> -P edit_hull_wings.py -- <out.blend>
import bpy, bmesh, sys, math
from mathutils import Vector

OUT = sys.argv[sys.argv.index('--') + 1]
ROOT = bpy.data.objects['InternationalMoth']
COL = ROOT.users_collection[0]
L, X0 = 3.355, -1.6775

# ---- lines table: t = 0 transom .. 1 bow -------------------------------
# Pass 9 (2026-12-16, Grant: "shallow plumb bow"): majority hull type of photos
# 2/3/6/7 (incl. Swift). Flat deck ~0.33, max depth ~0.43 near mid-length, bottom
# sweeping up from ~70 % to a ~0.21 m deep near-plumb stem with a slight
# top-forward overhang (photo 7). Photos 1/4 (deep dreadnought) set aside.
T_   = [0.00, 0.15, 0.30, 0.45, 0.55, 0.70, 0.85, 0.93, 0.975, 1.00]
KEEL = [-0.047,  -0.051,  -0.054,  -0.051,  -0.044,  -0.023,  0.014,  0.041,  0.059,  0.07]   # one fair cubic (no knuckle/divot) through the photo-7 camera-matched keel, max dev 0.8 cm
DECKZ = [0.325, 0.330, 0.332, 0.333, 0.333, 0.333, 0.333, 0.333, 0.332, 0.330]
HALF = [0.140, 0.160, 0.172, 0.175, 0.175, 0.168, 0.140, 0.108, 0.072, 0.030]
EXPB = [3.8, 3.6, 3.3, 3.1, 3.0, 2.9, 2.7, 2.5, 2.3, 2.0]   # bottom boxiness
TUMB = [0.08, 0.08, 0.09, 0.10, 0.10, 0.10, 0.09, 0.07, 0.05, 0.02]
CROWN = [0.020, 0.020, 0.020, 0.025, 0.030, 0.035, 0.035, 0.030, 0.020, 0.000]   # light deck camber
STEM_RAKE = 0.015                                # >0: forefoot 1.5 cm ahead of the deck edge (photo 7, camera-matched)
BEV = [0.020] * 10                               # deck-edge bevel: constant, so the sheer stays straight (Grant: no forward dip)
NBL, NSI, NBV, NDK = 12, 4, 2, 8               # half-section segments: bilge, side, bevel, deck
I_CHINE, I_DECKEDGE = 1 + NBL + NSI, 1 + NBL + NSI + NBV
X_MAST, X_BOARD = L / 2 - 0.96, L / 2 - 1.48     # stations from the bow (photo 4)
X_RUDDER = X0 - 0.35                             # stock 0.35 m aft of the transom (photo 8, Grant 2026-12-16)
STRUT_RAKE = math.radians(0)                     # struts square to the hull: apparent lean flips with viewpoint (photos 4 vs 6/7)


def pchip(xs, ys, x):
    n = len(xs)
    h = [xs[i + 1] - xs[i] for i in range(n - 1)]
    d = [(ys[i + 1] - ys[i]) / h[i] for i in range(n - 1)]
    m = [d[0]] + [0.0 if d[i - 1] * d[i] <= 0 else 2 * d[i - 1] * d[i] / (d[i - 1] + d[i])
                  for i in range(1, n - 1)] + [d[-1]]
    i = max(0, min(n - 2, next((k for k in range(n - 1) if x <= xs[k + 1]), n - 2)))
    s = (x - xs[i]) / h[i]
    return ((2 * s**3 - 3 * s**2 + 1) * ys[i] + (s**3 - 2 * s**2 + s) * h[i] * m[i]
            + (-2 * s**3 + 3 * s**2) * ys[i + 1] + (s**3 - s**2) * h[i] * m[i + 1])


def kill(prefixes):
    for o in list(bpy.data.objects):
        if any(o.name.startswith(p) for p in prefixes):
            bpy.data.objects.remove(o, do_unlink=True)


def mat(name):
    return bpy.data.materials[name]


def finish(bm, name, material, smooth=True):
    me = bpy.data.meshes.new(name)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    for p in me.polygons:
        p.use_smooth = smooth
    me.materials.append(mat(material))
    o = bpy.data.objects.new(name, me)
    COL.objects.link(o); o.parent = ROOT
    return o


def section_params(t):
    k, dk, hb = pchip(T_, KEEL, t), pchip(T_, DECKZ, t), pchip(T_, HALF, t)
    bev = pchip(T_, BEV, t); ins = min(bev * 0.9, 0.4 * hb)
    zch = dk - bev; zm = min(k + 0.42 * (dk - k), zch - 0.01)
    return k, dk, hb, bev, ins, zch, zm, pchip(T_, EXPB, t), pchip(T_, CROWN, t)


def half_section(t):
    """Keel centre -> rounded bilge -> vertical side -> bevel chine -> cambered deck -> deck centre."""
    k, dk, hb, bev, ins, zch, zm, eb, cr = section_params(t)
    pts = []
    for i in range(NBL + 1):
        ph = -math.pi / 2 + math.pi / 2 * i / NBL
        pts.append((hb * abs(math.cos(ph)) ** (2 / eb), zm - (zm - k) * abs(math.sin(ph)) ** (2 / eb)))
    pts += [(hb, zm + (zch - zm) * i / NSI) for i in range(1, NSI + 1)]
    pts += [(hb - ins * i / NBV, zch + bev * i / NBV) for i in range(1, NBV + 1)]
    w = hb - ins
    for j in range(1, NDK + 1):
        y = w * (1 - j / NDK)
        pts.append((y, dk + cr * (1 - (y / w) ** 2)))
    return pts


def section(t):
    h = half_section(t)
    return h + [(-y, z) for y, z in reversed(h[1:-1])]


def build_hull():
    kill(['Hull', 'Bow_Pod'])
    NS = 96
    NR = len(section(0.5)); nh = NBL + NSI + NBV + NDK + 1
    sharp = {I_CHINE, I_DECKEDGE, 2 * nh - 2 - I_CHINE, 2 * nh - 2 - I_DECKEDGE}
    bm = bmesh.new(); uv = bm.loops.layers.uv.new('UVMap')
    rings = []
    for j in range(NS + 1):
        u = j / NS
        t = 0.5 - 0.5 * math.cos(math.pi * u)    # cluster at stem and transom
        t = 0.35 * u + 0.65 * t
        k, dk = pchip(T_, KEEL, t), pchip(T_, DECKZ, t)
        sh = abs(STEM_RAKE) * max(0.0, (t - 0.80) / 0.20) ** 2
        def setback(z):                          # positive rake recedes the top, negative the forefoot
            r = max(0.0, min(1.0, (z - k) / (dk - k)))
            return sh * (r if STEM_RAKE > 0 else 1 - r) ** 1.3
        rings.append((t, [bm.verts.new((X0 + L * t - setback(z), y, z)) for y, z in section(t)]))
    for j in range(NS):
        (ta, a), (tb, b) = rings[j], rings[j + 1]
        for i in range(NR):
            i2 = (i + 1) % NR
            f = bm.faces.new((a[i], b[i], b[i2], a[i2]))
            for lp, (tt, ii) in zip(f.loops, ((ta, i), (tb, i), (tb, i + 1), (ta, i + 1))):
                lp[uv].uv = (tt, ii / NR)
        for i in sharp:                          # crisp chine and deck edge
            e = bm.edges.get((a[i], b[i]))
            if e:
                e.smooth = False
    cap_t = bm.faces.new(rings[0][1]); cap_b = bm.faces.new(rings[-1][1])
    bm.normal_update()
    for e in cap_t.edges:
        e.smooth = False                         # hard transom corner
    o = finish(bm, 'Hull', 'Mat_Hull_Gelcoat')
    for p in o.data.polygons:
        if len(p.vertices) > 4:
            p.use_smooth = False
    return o


def tube(bm, p0, p1, r, seg=12):
    p0, p1 = Vector(p0), Vector(p1)
    d = (p1 - p0).normalized()
    a = d.orthogonal().normalized(); b = d.cross(a)
    r0 = [bm.verts.new(p0 + r * (math.cos(2 * math.pi * i / seg) * a + math.sin(2 * math.pi * i / seg) * b)) for i in range(seg)]
    r1 = [bm.verts.new(v.co + (p1 - p0)) for v in r0]
    for i in range(seg):
        bm.faces.new((r0[i], r0[(i + 1) % seg], r1[(i + 1) % seg], r1[i]))
    bm.faces.new(r0); bm.faces.new(r1)


def polytube(name, pts, r, material='Mat_Carbon'):
    bm = bmesh.new()
    for a, b in zip(pts, pts[1:]):
        tube(bm, a, b, r)
    for p in pts[1:-1]:
        bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=6, radius=r * 1.02,
                                  matrix=__import__('mathutils').Matrix.Translation(p))
    return finish(bm, name, material)


def deck_z(x, y=0.0):
    t = min(1.0, max(0.0, (x - X0) / L))
    k, dk, hb, bev, ins, zch, zm, eb, cr = section_params(t)
    w, ay = hb - ins, abs(y)
    if ay <= w:
        return dk + cr * (1 - (ay / w) ** 2)
    return dk - bev * min(1.0, (ay - w) / max(ins, 1e-6))


def wmin_z(o):
    return min((o.matrix_world @ Vector(c)).z for c in o.bound_box)


def shift(names, dx=0.0, dz=0.0):
    for n in names:
        o = bpy.data.objects.get(n)
        if o:
            o.location.x += dx; o.location.z += dz
    bpy.context.view_layer.update()


def layout():
    """Move rig and board to their stations; absolute targets, so re-runnable."""
    pm = bpy.data.objects['Pivot_Mast']
    dx = X_MAST - pm.matrix_world.translation.x
    dz = deck_z(X_MAST) - pm.matrix_world.translation.z
    shift(['Pivot_Mast', 'Pivot_Boom', 'Mast_Reference', 'Mainsail_Reference', 'Boom_Reference', 'Deck_Step_Casting'], dx, dz)
    pc = bpy.data.objects['Pivot_Centerboard']
    dxb = X_BOARD - pc.matrix_world.translation.x
    shift(['Pivot_Centerboard', 'Deck_Board_Case'], dxb, 0.0)
    for n in ['Deck_Board_Case', 'Deck_Cleat_Block_Port', 'Deck_Cleat_Block_Stbd']:   # sit on the new deck
        o = bpy.data.objects.get(n)
        if o:
            c = sum((o.matrix_world @ Vector(v) for v in o.bound_box), Vector()) / 8
            o.location.z += deck_z(c.x, c.y) - 0.004 - wmin_z(o)
    bpy.context.view_layer.update()
    mast = bpy.data.objects['Mast_Reference']
    top = max((mast.matrix_world @ v.co for v in mast.data.vertices), key=lambda p: p.z)
    hounds = (X_MAST + (top.x - X_MAST) * 0.88, 0.0, deck_z(X_MAST) + (top.z - deck_z(X_MAST)) * 0.88)
    kill(['Stay_Reference_0', 'Deck_Wand_Linkage', 'Deck_Control_Line_'])
    polytube('Stay_Reference_0', [hounds, (L / 2 - 0.03, 0, deck_z(L / 2 - 0.03) + 0.01)], 0.0025, 'Mat_Rigging_Wire')
    xs = [1.45, 1.2, 1.0, X_MAST + 0.08]
    polytube('Deck_Wand_Linkage', [(L / 2 - 0.02, 0, deck_z(L / 2 - 0.05) + 0.012)] + [(x, 0.0, deck_z(x) + 0.018) for x in xs]
             + [(X_MAST, 0.045, deck_z(X_MAST) + 0.018), (X_BOARD + 0.12, 0.0, deck_z(X_BOARD) + 0.05)], 0.005, 'Mat_Metal')
    for sgn, side in ((1, 'Port'), (-1, 'Stbd')):
        polytube(f'Deck_Control_Line_{side}', [(x, sgn * (0.13 - 0.07 * i / 5), deck_z(x, 0.1) + 0.008)
                                               for i, x in enumerate([-1.07, -0.7, -0.3, 0.1, 0.45, X_MAST - 0.06])], 0.003, 'Mat_Rigging_Wire')
    appendages()
    return hounds


def reparent(o, parent):
    mw = o.matrix_world.copy(); o.parent = parent
    o.matrix_parent_inverse = parent.matrix_world.inverted(); o.matrix_world = mw


def stretch_z(o, z_fixed, z_from, z_to):
    """Linearly remap world z so z_from -> z_to while z_fixed stays put (mesh data, no transform)."""
    mw, mi = o.matrix_world, o.matrix_world.inverted()
    for v in o.data.vertices:
        w = mw @ v.co
        w.z = z_fixed + (w.z - z_fixed) * (z_to - z_fixed) / (z_from - z_fixed)
        v.co = mi @ w


def rake_point(p, c, r):
    """Rotate world point p about the Y axis through c; negative r swings a point below c forward (+X)."""
    dx, dz = p.x - c.x, p.z - c.z
    return Vector((c.x + dx * math.cos(r) + dz * math.sin(r), p.y, c.z - dx * math.sin(r) + dz * math.cos(r)))


def rake(blade, followers, c, r):
    """Rake a strut mesh about c; carry the horizontal foil/flap pivot along without pitching them."""
    mw, mi = blade.matrix_world, blade.matrix_world.inverted()
    bot = min((mw @ v.co for v in blade.data.vertices), key=lambda p: p.z)
    for v in blade.data.vertices:
        v.co = mi @ rake_point(mw @ v.co, c, r)
    d = rake_point(bot, c, r) - bot
    for o in followers:
        o.location += Vector((d.x, 0.0, d.z))
    bpy.context.view_layer.update()


def appendages():
    ob = bpy.data.objects
    dt = deck_z(X0 + 0.02)                       # deck height at the transom
    # rudder: stock aft on a longer gantry, head at deck level, foil depth kept
    pr = ob['Pivot_Rudder']; old = pr.matrix_world.translation.copy()
    new = Vector((X_RUDDER, 0.0, dt - 0.05)); d = new - old
    pr.location += d; bpy.context.view_layer.update()
    for n in ('Foil_Rudder', 'Pivot_Flap_Rudder'):
        ob[n].location.z -= d.z
    bpy.context.view_layer.update()
    blade = ob['Rudder']
    zs = [(blade.matrix_world @ v.co).z for v in blade.data.vertices]
    stretch_z(blade, max(zs), min(zs), min(zs) - d.z)
    kill(['Gantry_'])
    # gantry (photos 4, 8): per side a triangle in profile - upper arm aft at deck level, lower arm
    # rising from low on the transom - both closing on a vertical rudder-head cheek; arms converge in plan
    zt, zb = dt - 0.03, dt - 0.22                # rudder head top / bottom
    yh, xh = 0.032, X_RUDDER + 0.03              # cheek offset either side of the blade, head station
    zl = pchip(T_, KEEL, 0.0) + 0.07             # lower arm root, just above the transom bottom
    for sgn, side in ((1, 'Port'), (-1, 'Stbd')):
        polytube(f'Gantry_Frame_{side}', [(X0 + 0.06, sgn * 0.15, dt - 0.02), (xh, sgn * yh, zt)], 0.018)
        polytube(f'Gantry_Frame_Lower_{side}', [(X0 + 0.04, sgn * 0.11, zl), (xh, sgn * yh, zb)], 0.016)
        polytube(f'Gantry_Head_{side}', [(xh, sgn * yh, zb - 0.02), (xh, sgn * yh, zt + 0.02)], 0.022)
    polytube('Gantry_Head_Cross', [(xh + 0.035, 0.05, zt), (xh + 0.035, -0.05, zt)], 0.012)   # bridge aft of the blade
    # main board: blade top up to the new deck through the case
    db = ob['Daggerboard']
    zs = [(db.matrix_world @ v.co).z for v in db.data.vertices]
    stretch_z(db, min(zs), max(zs), deck_z(X_BOARD) + 0.03)
    zk = pchip(T_, KEEL, (X_BOARD - X0) / L)
    rake(db, [ob['Foil_Main'], ob['Pivot_Flap_Main']], Vector((X_BOARD, 0, zk)), -STRUT_RAKE)
    ob['Deck_Board_Case'].location.x -= (deck_z(X_BOARD) - zk) * math.tan(STRUT_RAKE)
    rb = ob['Rudder']
    rake(rb, [ob['Foil_Rudder'], ob['Pivot_Flap_Rudder']], new, -STRUT_RAKE)
    # bowsprit at deck level; wand ~1.45 m hanging from its tip, trailing 10 deg
    bs = ob['Bowsprit']
    bs.location.z += (deck_z(L / 2 - 0.05) - 0.035) - max((bs.matrix_world @ Vector(c)).z for c in bs.bound_box)
    bpy.context.view_layer.update()
    tip = max((bs.matrix_world @ v.co for v in bs.data.vertices), key=lambda p: p.x)
    pw = ob['Pivot_Wand']; pw.rotation_euler = (0, 0, 0)
    pw.location += Vector((tip.x - 0.01, 0.0, tip.z - 0.02)) - pw.matrix_world.translation
    bpy.context.view_layer.update()
    kill(['Wand'])
    p0 = pw.matrix_world.translation.copy(); a = math.radians(25)   # rest pose trailing 25 deg (driven; photo 7 ~25, photo 6 ~40, photo 4 ~0)
    p1 = p0 + 1.52 * Vector((-math.sin(a), 0, -math.cos(a)))
    w = polytube('Wand', [p0, p1], 0.007); reparent(w, pw)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * 0.14, v.co.y * 0.012, v.co.z * 0.05)) + p1 + Vector((-0.03, 0, 0.0))
    wp = finish(bm, 'Wand_Paddle', 'Mat_Carbon', smooth=False); reparent(wp, pw)
    # foils / board / rudder blade are white in every reference photo
    m = bpy.data.materials['Mat_Foil_Carbon']; m.diffuse_color = (0.86, 0.87, 0.88, 1)
    bsdf = m.node_tree.nodes.get('Principled BSDF') if m.use_nodes else None
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (0.86, 0.87, 0.88, 1)


def build_wings(hounds):
    kill(['Rack_', 'Trampoline_', 'Tramp_Lacing_', 'Deck_Hiking_Strap_', 'Stay_Reference_1', 'Stay_Reference_2', 'Wing_', 'Deck_Mainsheet_Bridle'])
    YT, ZT = 1.105, 0.333 + 0.93 * math.tan(math.radians(41))   # 41 deg dihedral: photo 3 (side-on) ~41, photo 4 ~45; no published figure
    XF_H, XF_T = -0.20, -0.63                    # photo 8: wing root spans ~56-84 % LOA from the bow, no forward brace,
    XA_H, XA_T = -1.14, -1.50                    # near-constant ~0.9 m chord, swept aft ~0.4 m at the tip
    for sgn, side in ((1, 'Port'), (-1, 'Stbd')):
        P = lambda x, y, z: (x, sgn * y, z)
        rf, ra = (XF_H, 0.04, deck_z(XF_H) + 0.022), (XA_H, 0.04, deck_z(XA_H) + 0.022)
        tf, ta = (XF_T, YT, ZT), (XA_T, YT, ZT)
        ext = lambda a, b, d: tuple(Vector(b) + (Vector(b) - Vector(a)).normalized() * d)
        polytube(f'Rack_Frame_{side}', [P(*rf), P(*ext(rf, tf, 0.05))], 0.024)        # straight bars, ends proud
        polytube(f'Rack_Cross_Rear_{side}', [P(*ra), P(*ext(ra, ta, 0.05))], 0.024)
        polytube(f'Rack_Outer_{side}', [P(*ext(ta, tf, 0.06)), P(*ext(tf, ta, 0.06))], 0.021)
        # trampoline: taut sheet from the hull deck edge to the outer tube, over the bars
        bm = bmesh.new(); uv = bm.loops.layers.uv.new('UVMap')
        NU, NV = 16, 8
        def tp(u, v, lift=0.0):
            xr = XF_H + 0.03 + (XA_H - 0.03 - XF_H - 0.03) * u
            xt = XF_T + 0.03 + (XA_T - 0.03 - XF_T - 0.03) * u
            yr = pchip(T_, HALF, (xr - X0) / L) * 0.80
            zr = deck_z(xr, yr) + 0.012
            x, y = xr + (xt - xr) * v, yr + (YT + 0.012 - yr) * v
            z = zr + (ZT + 0.026 - zr) * v - 0.010 * math.sin(math.pi * u) * math.sin(math.pi * v) + lift
            return P(x, y, z)
        grid = [[bm.verts.new(tp(i / NU, j / NV)) for j in range(NV + 1)] for i in range(NU + 1)]
        for i in range(NU):
            for j in range(NV):
                f = bm.faces.new((grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]))
                for lp, (a, b) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
                    lp[uv].uv = (a / NU, b / NV)
        o = finish(bm, f'Trampoline_{side}', 'Mat_Trampoline')
        m = o.modifiers.new('Thick', 'SOLIDIFY'); m.thickness = 0.006; m.offset = -1
        bm = bmesh.new(); prev = None            # hiking strap on the tramp
        for i in range(13):
            u = 0.12 + 0.72 * i / 12
            pr = [bm.verts.new(tp(u, v, 0.004 + 0.022 * math.sin(math.pi * i / 12))) for v in (0.50, 0.545)]
            if prev:
                bm.faces.new((prev[0], pr[0], pr[1], prev[1]))
            prev = pr
        o = finish(bm, f'Deck_Hiking_Strap_{side}', 'Mat_Hiking_Strap')
        m = o.modifiers.new('Thick', 'SOLIDIFY'); m.thickness = 0.004
        polytube(f'Stay_Reference_{1 if sgn > 0 else 2}', [hounds, P(XF_T, YT, ZT + 0.02)], 0.0025, 'Mat_Rigging_Wire')
    zb = deck_z(XA_H) + 0.022 + (ZT - deck_z(XA_H) - 0.022) * 0.48
    polytube('Deck_Mainsheet_Bridle', [(XA_H + 0.14, 0.55, zb), (XA_H - 0.05, 0, zb - 0.16), (XA_H + 0.14, -0.55, zb)], 0.003, 'Mat_Rigging_Wire')


build_hull()
build_wings(layout())
for o in bpy.data.objects:                       # depsgraph tidy
    o.select_set(False)
bpy.ops.wm.save_as_mainfile(filepath=OUT, check_existing=False)
print('@@ saved', OUT)
