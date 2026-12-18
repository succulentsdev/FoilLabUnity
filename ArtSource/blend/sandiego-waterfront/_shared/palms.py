"""Shared high-quality palm models for the San Diego waterfront landmarks (runs inside Blender; real metres, Z up, origin at the trunk base).

API (all you need):
    import sys, os; sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "_shared"))   # from a landmark folder
    import palms
    palms.make_templates()                     # once per Blender session: builds + textures the template meshes (textures cached in _shared/textures)
    ob = palms.place("fan",  x, y, z, scale=1.0, yaw=0.0, name="palm")   # Mexican fan palm  (Washingtonia robusta): ~12 m, slim curved trunk, dead-frond skirt, dense fan head
    ob = palms.place("fan2", x, y, z, ...)     # a second, shorter fan palm variant (~8 m, fuller head) so a row does not look cloned
    ob = palms.place("date", x, y, z, ...)     # Canary Island date palm (Phoenix canariensis): ~8 m, thick diamond-scar trunk, big crown of 45 arching pinnate fronds
    # place() returns a LINKED DUPLICATE (shared mesh data) linked to the active scene collection (or pass coll=...); add it to the list you hand to sd_common.export().
    palms.place_many(kind_xyz_list)            # [(kind, x, y, z), ...] -> list of objects with random scale / yaw / lean variation (seeded)
Geometry is real (serrated frond blades, leaflets), no alpha cutouts, so it exports to glTF as plain opaque double-sided meshes.
Tris: fan ~1.2k, fan2 ~0.9k, date ~3.3k.  Textures: numpy-generated PNGs (bark ring / diamond bark / thatch / fan blade / pinnate leaflet).
"""
import os, math, random
import numpy as np
import bpy, bmesh

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "textures")
_templates = {}
_mats = {}


# ---- textures -------------------------------------------------------------------------------------------------------------------------------
def _noise(h, w, cell, seed, passes=2):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell), max(2, w // cell)
    g = rng.random((gh, gw))
    out = np.kron(g, np.ones((h // gh + 1, w // gw + 1)))[:h, :w]
    for _ in range(passes):
        for ax in (0, 1):
            k = max(1, cell // 2)
            out = sum(np.roll(out, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    return (out - out.min()) / max(1e-6, out.max() - out.min())


def _col(c): return np.array(c, dtype=np.float32) / 255.0


def _save(name, rgb):
    h, w, _ = rgb.shape
    rgba = np.ones((h, w, 4), dtype=np.float32); rgba[..., :3] = np.clip(rgb, 0, 1)
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = os.path.join(TEX, name + ".png"); img.file_format = "PNG"; img.save()
    bpy.data.images.remove(img)


def make_textures():
    os.makedirs(TEX, exist_ok=True)
    # fan palm bark: grey-brown, horizontal leaf-scar rings every 1/8 of the 2 m tile, vertical cracks
    S = 256
    y = np.linspace(0, 1, S)[:, None] * np.ones((1, S))
    n = _noise(S, S, 8, 9, 1) * 0.6 + _noise(S, S, 3, 19, 1) * 0.4
    img = _col((128, 112, 92))[None, None, :] * (0.65 + 0.55 * n[..., None])
    ring = (y * 8 % 1.0)
    img[ring < 0.16] *= 0.55
    img[(ring > 0.16) & (ring < 0.24)] *= 1.12
    crack = _noise(S, S, 4, 5, 0)[..., None]
    img *= 0.85 + 0.3 * (crack > 0.5)
    _save("palm_bark_ring", img)
    # date palm bark: diamond leaf-base lattice, 6 around x 4 rows per tile, warm tan-brown, dark joints
    S = 256
    yy, xx = np.mgrid[0:S, 0:S] / S
    u = xx * 6.0; v = yy * 4.0
    d = np.abs((u % 1.0) - 0.5) + np.abs((v % 1.0) - 0.5)           # diamond distance
    d2 = np.abs(((u + 0.5) % 1.0) - 0.5) + np.abs(((v + 0.5) % 1.0) - 0.5)
    dd = np.minimum(d, d2)
    n = _noise(S, S, 6, 21, 1)
    base = _col((142, 112, 78))[None, None, :] * (0.7 + 0.5 * n[..., None])
    scar = (dd < 0.36)[..., None]
    img = np.where(scar, base * 1.08, base * 0.45)
    img[(dd > 0.36) & (dd < 0.42)] *= 0.8
    img *= (0.88 + 0.24 * _noise(S, S, 3, 23, 1))[..., None]
    _save("palm_bark_diamond", img)
    # thatch (dead fronds hanging on a fan palm): straw-brown vertical strands
    S = 128
    n = _noise(S, 16, 2, 31, 0); n = np.repeat(n, 8, axis=1)[:, :S]
    n = np.resize(n, (S, S))
    img = _col((150, 124, 80))[None, None, :] * (0.6 + 0.6 * n[..., None])
    _save("palm_thatch", img)
    # fan blade: u = along the blade width, v = 0 at the stalk .. 1 at the tips; yellow-green with radial folds
    S = 128
    yy, xx = np.mgrid[0:S, 0:S] / S
    folds = 0.5 + 0.5 * np.cos(xx * 2 * math.pi * 14)
    n = _noise(S, S, 8, 41, 1)
    img = _col((86, 118, 52))[None, None, :] * (0.72 + 0.35 * folds[..., None] + 0.2 * n[..., None])
    img = img * (0.8 + 0.4 * yy[..., None]) + _col((50, 40, 10)) * (yy[..., None] > 0.93) * 0.3
    _save("palm_frond_fan", img)
    # pinnate leaflet: v along the leaflet (0 at the rachis), deep green, mid vein, paler tip
    S = 128
    yy, xx = np.mgrid[0:S, 0:S] / S
    vein = np.exp(-((xx - 0.5) / 0.04) ** 2)
    n = _noise(S, S, 6, 43, 1)
    img = _col((54, 96, 40))[None, None, :] * (0.7 + 0.45 * n[..., None]) * (0.85 + 0.35 * yy[..., None])
    img += vein[..., None] * _col((40, 40, 14)) * 0.5
    _save("palm_frond_pin", img)
    print("palm textures ->", TEX)


def _mat(name, tex=None, rgb=None, rough=0.8):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(TEX, tex + ".png"), check_existing=True)
        t.image.colorspace_settings.name = "sRGB"; t.interpolation = "Linear"
        nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    else:
        b.inputs["Base Color"].default_value = tuple((c / 255.0) ** 2.2 for c in rgb) + (1,)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = 0.0
    try: b.inputs["Specular IOR Level"].default_value = 0.25
    except KeyError: pass
    m.use_backface_culling = False
    _mats[name] = m; return m


# ---- mesh helper ----------------------------------------------------------------------------------------------------------------------------
class _B:
    def __init__(s):
        s.bm = bmesh.new(); s.uvl = s.bm.loops.layers.uv.new("UVMap"); s.mats = []
    def mi(s, m):
        if m not in s.mats: s.mats.append(m)
        return s.mats.index(m)
    def face(s, pts, uvs, m, up=None):
        vs = [s.bm.verts.new(p) for p in pts]
        try: f = s.bm.faces.new(vs)
        except ValueError: return
        if up is not None:     # wind so the normal points to `up` side
            f.normal_update(); n = f.normal
            if n[0] * up[0] + n[1] * up[1] + n[2] * up[2] < 0: f.normal_flip()
        f.material_index = s.mi(m); f.smooth = True
        for l, uv in zip(f.loops, uvs): l[s.uvl].uv = uv
    def build(s, name):
        for v in s.bm.verts: pass
        me = bpy.data.meshes.new(name); s.bm.to_mesh(me); s.bm.free()
        for m in s.mats: me.materials.append(m)
        me.update(); return bpy.data.objects.new(name, me)


def _tube(b, path, radii, sides, mat, vtile, turns=1.0):
    """Vertical-ish tube along path points (list of (x,y,z)), ring in the horizontal plane."""
    rings = []
    for (x, y, z), r in zip(path, radii):
        rings.append([(x + r * math.cos(2 * math.pi * k / sides), y + r * math.sin(2 * math.pi * k / sides), z) for k in range(sides)])
    zs = [0.0]
    for i in range(1, len(path)): zs.append(zs[-1] + math.dist(path[i], path[i - 1]))
    for i in range(len(path) - 1):
        for k in range(sides):
            k2 = (k + 1) % sides; a, c = rings[i], rings[i + 1]
            ctr = (a[k][0] + a[k2][0], a[k][1] + a[k2][1], 0.0)
            b.face([a[k], a[k2], c[k2], c[k]], [(k / sides * turns, zs[i] / vtile), ((k + 1) / sides * turns, zs[i] / vtile), ((k + 1) / sides * turns, zs[i + 1] / vtile), (k / sides * turns, zs[i + 1] / vtile)],
                   mat, up=(ctr[0] - 2 * path[i][0], ctr[1] - 2 * path[i][1], 0))
    return rings


def _norm(v):
    l = math.sqrt(sum(c * c for c in v)) or 1.0
    return tuple(c / l for c in v)
def _cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def _add(a, b, s=1.0): return (a[0] + b[0] * s, a[1] + b[1] * s, a[2] + b[2] * s)


# ---- fan palm ---------------------------------------------------------------------------------------------------------------------------------
def _fan(seed, H, nfronds, skirt_len, lean):
    rnd = random.Random(seed); b = _B()
    bark, thatch, blade, rach = _mat("palm_bark_ring", "palm_bark_ring", rough=0.95), _mat("palm_thatch", "palm_thatch", rough=0.95), _mat("palm_frond_fan", "palm_frond_fan", rough=0.7), _mat("palm_rachis", rgb=(112, 120, 66), rough=0.7)
    ang = rnd.uniform(0, 6.28); n = 14
    path, radii = [], []
    for i in range(n + 1):
        t = i / n; z = H * t
        off = lean * (t ** 2) * H * 0.35
        path.append((math.cos(ang) * off, math.sin(ang) * off, z))
        radii.append(0.30 - 0.11 * t + 0.16 * max(0, 1 - t * 14) ** 2 + 0.02 * math.sin(t * 25))
    _tube(b, path, radii, 10, bark, 2.0, 1.0)
    top = path[-1]
    # skirt of dead fronds
    for layer, (r0, r1, ph) in enumerate(((0.26, 0.95, 0.0), (0.22, 0.75, 0.2))):
        ng = 16
        for k in range(ng):
            a0 = 2 * math.pi * (k + ph) / ng; a1 = 2 * math.pi * (k + 1 + ph) / ng; am = (a0 + a1) / 2
            ln = skirt_len * (0.75 + 0.35 * rnd.random()) * (0.85 if layer else 1.0)
            p0 = (top[0] + r0 * math.cos(a0), top[1] + r0 * math.sin(a0), top[2] - 0.2)
            p1 = (top[0] + r0 * math.cos(a1), top[1] + r0 * math.sin(a1), top[2] - 0.2)
            q = (top[0] + r1 * math.cos(am), top[1] + r1 * math.sin(am), top[2] - 0.2 - ln)
            qm = (top[0] + (r0 + r1) * 0.5 * math.cos(am), top[1] + (r0 + r1) * 0.5 * math.sin(am), top[2] - 0.2 - ln * 0.45)
            b.face([p0, p1, q], [(0, 1), (1, 1), (0.5, 0)], thatch, up=(math.cos(am), math.sin(am), 0.2))
    # fronds: elevation from young/upright to old/drooping
    ga = 2.399963
    for f in range(nfronds):
        t = f / max(1, nfronds - 1)
        elev = math.radians(74 - 96 * t + rnd.uniform(-5, 5))
        az = f * ga + rnd.uniform(-0.2, 0.2)
        lp = (0.9 + 1.5 * t) * (0.9 + 0.2 * rnd.random()); R = (0.85 + 0.55 * t) * (0.9 + 0.2 * rnd.random())
        d = (math.cos(az) * math.cos(elev), math.sin(az) * math.cos(elev), math.sin(elev))
        # petiole: 4-segment arc bending down
        pts = []; cur = (top[0], top[1], top[2] + 0.1)
        for s in range(5):
            tt = s / 4.0; pts.append((top[0] + d[0] * lp * tt, top[1] + d[1] * lp * tt, top[2] + 0.1 + d[2] * lp * tt - 0.45 * lp * tt * tt * (0.4 + t)))
        side = _norm(_cross(d, (0, 0, 1))) if abs(d[2]) < 0.97 else (1, 0, 0)
        for s in range(4):
            w0, w1 = 0.05 * (1 - 0.3 * s / 4), 0.05 * (1 - 0.3 * (s + 1) / 4)
            b.face([_add(pts[s], side, -w0), _add(pts[s], side, w0), _add(pts[s + 1], side, w1), _add(pts[s + 1], side, -w1)], [(0, 0), (1, 0), (1, 1), (0, 1)], rach, up=(0, 0, 1))
        P = pts[-1]
        fw = _norm((pts[-1][0] - pts[-2][0], pts[-1][1] - pts[-2][1], pts[-1][2] - pts[-2][2]))
        side = _norm(_cross(fw, (0, 0, 1))) if abs(fw[2]) < 0.97 else (1, 0, 0)
        upn = _norm(_cross(side, fw))
        nseg = 13; spread = math.radians(168)
        tips, vals = [], []
        for k in range(nseg + 1):
            al = -spread / 2 + spread * k / nseg
            dirv = (fw[0] * math.cos(al) + side[0] * math.sin(al), fw[1] * math.cos(al) + side[1] * math.sin(al), fw[2] * math.cos(al) + side[2] * math.sin(al))
            drop = 0.22 + 0.32 * t + 0.30 * abs(math.sin(al))
            tips.append(((P[0] + dirv[0] * R + upn[0] * 0.05, P[1] + dirv[1] * R + upn[1] * 0.05, P[2] + dirv[2] * R - drop * R * 0.9), al))
            am = al + spread / nseg / 2
            dv = (fw[0] * math.cos(am) + side[0] * math.sin(am), fw[1] * math.cos(am) + side[1] * math.sin(am), fw[2] * math.cos(am) + side[2] * math.sin(am))
            vals.append((P[0] + dv[0] * R * 0.66, P[1] + dv[1] * R * 0.66, P[2] + dv[2] * R * 0.66 - (drop * 0.4) * R * 0.9))
        for k in range(nseg):
            u0, u1 = k / nseg, (k + 1) / nseg
            b.face([P, tips[k][0], vals[k]], [(0.5, 0), (u0, 1), ((u0 + u1) / 2, 0.6)], blade, up=(0, 0, 1))
            b.face([P, vals[k], tips[k + 1][0]], [(0.5, 0), ((u0 + u1) / 2, 0.6), (u1, 1)], blade, up=(0, 0, 1))
    return b.build("palm_fan_%d" % seed)


# ---- Canary Island date palm --------------------------------------------------------------------------------------------------------------------
def _date(seed, H, nfronds):
    rnd = random.Random(seed); b = _B()
    bark, blade, rach = _mat("palm_bark_diamond", "palm_bark_diamond", rough=0.95), _mat("palm_frond_pin", "palm_frond_pin", rough=0.65), _mat("palm_rachis", rgb=(112, 120, 66), rough=0.7)
    n = 12; ang = rnd.uniform(0, 6.28); path, radii = [], []
    for i in range(n + 1):
        t = i / n; off = 0.25 * t * t * H * 0.15
        path.append((math.cos(ang) * off, math.sin(ang) * off, H * t))
        radii.append(0.52 + 0.20 * max(0, 1 - t * 9) ** 2 - 0.05 * t + 0.16 * (t > 0.92) + 0.03 * math.sin(t * 20))
    _tube(b, path, radii, 14, bark, 2.0, 1.0)
    top = path[-1]
    # crown bulb (cut frond bases)
    for k in range(14):
        a0 = 2 * math.pi * k / 14; a1 = 2 * math.pi * (k + 1) / 14
        pa = (top[0] + 0.68 * math.cos(a0), top[1] + 0.68 * math.sin(a0), top[2] - 0.05); pb = (top[0] + 0.68 * math.cos(a1), top[1] + 0.68 * math.sin(a1), top[2] - 0.05)
        pc = (top[0] + 0.25 * math.cos((a0 + a1) / 2), top[1] + 0.25 * math.sin((a0 + a1) / 2), top[2] + 0.45)
        b.face([pa, pb, pc], [(0, 0), (1, 0), (0.5, 1)], bark, up=(math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2), 0.5))
    ga = 2.399963
    for f in range(nfronds):
        t = f / (nfronds - 1)                      # 0 = youngest, upright; 1 = oldest, drooping
        elev = math.radians(78 - 88 * t + rnd.uniform(-6, 6))
        az = f * ga + rnd.uniform(-0.15, 0.15)
        L = (3.2 + 2.4 * min(1, t * 2.2)) * (0.92 + 0.16 * rnd.random())
        g = 0.10 + 0.50 * t
        dh = (math.cos(az), math.sin(az)); side = (-dh[1], dh[0], 0.0)
        base = (top[0] + dh[0] * 0.25, top[1] + dh[1] * 0.25, top[2] + 0.35)
        def P(tt):
            hd = L * math.cos(elev) * tt * (1 - 0.12 * tt)
            return (base[0] + dh[0] * hd, base[1] + dh[1] * hd, base[2] + L * (math.sin(elev) * tt - g * tt * tt))
        nst = 24; pts = [P(0.06 + 0.94 * i / nst) for i in range(nst + 1)]
        # rachis strip
        for i in range(nst):
            w0 = 0.045 * (1 - 0.8 * i / nst); w1 = 0.045 * (1 - 0.8 * (i + 1) / nst)
            b.face([_add(pts[i], side, -w0), _add(pts[i], side, w0), _add(pts[i + 1], side, w1), _add(pts[i + 1], side, -w1)], [(0, 0), (1, 0), (1, 1), (0, 1)], rach, up=(0, 0, 1))
        for i in range(nst):
            tt = i / nst
            tang = _norm((pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1], pts[i + 1][2] - pts[i][2]))
            ll = (0.18 if tt < 0.08 else 1.0) * (1.1 - 0.7 * tt ** 1.3) * 0.95 * (0.9 + 0.2 * rnd.random())
            if tt > 0.9: ll *= 0.6
            for sd in (-1, 1):
                # leaflets sweep forward ~50 deg off the rachis, rise in a V, droop at the ends
                dv = _norm((tang[0] * 0.75 + side[0] * sd * 0.80, tang[1] * 0.75 + side[1] * sd * 0.80, tang[2] * 0.75 + 0.45))
                tip = (pts[i][0] + dv[0] * ll, pts[i][1] + dv[1] * ll, pts[i][2] + dv[2] * ll - 0.16 * ll)
                b.face([pts[i], pts[i + 1], tip], [(0.0, 0.0), (1.0, 0.0), (0.5, 1.0)], blade, up=(0, 0, 1))
    return b.build("palm_date_%d" % seed)


# ---- API --------------------------------------------------------------------------------------------------------------------------------------
def make_templates(force=False):
    """Build (and cache) the template objects. Not linked to any scene collection (never exported or rendered by themselves)."""
    if _templates and not force: return _templates
    if not os.path.exists(os.path.join(TEX, "palm_frond_pin.png")) or force: make_textures()
    _templates["fan"] = _fan(7, 12.0, 40, 3.2, 0.5)
    _templates["fan2"] = _fan(11, 8.0, 34, 2.6, -0.3)
    _templates["date"] = _date(5, 7.5, 46)
    for k, o in _templates.items(): print("palm template", k, "tris", sum(len(p.vertices) - 2 for p in o.data.polygons))
    return _templates


def place(kind, x, y, z, scale=1.0, yaw=0.0, name="palm", coll=None, tilt=(0.0, 0.0)):
    """Linked duplicate of a palm template at (x, y, z); yaw in degrees; `tilt` = (rx, ry) small lean in degrees."""
    t = make_templates()[kind]
    ob = bpy.data.objects.new("%s_%s" % (name, kind), t.data)
    ob.location = (x, y, z); ob.scale = (scale, scale, scale)
    ob.rotation_euler = (math.radians(tilt[0]), math.radians(tilt[1]), math.radians(yaw))
    (coll or bpy.context.scene.collection).objects.link(ob)
    return ob


def place_many(items, seed=1, coll=None, name="palm"):
    """items: [(kind, x, y, z), ...] -> objects with seeded scale (0.8-1.2), yaw and lean variation."""
    rnd = random.Random(seed); out = []
    for kind, x, y, z in items:
        out.append(place(kind, x, y, z, scale=rnd.uniform(0.8, 1.2), yaw=rnd.uniform(0, 360), name=name, coll=coll, tilt=(rnd.uniform(-2.5, 2.5), rnd.uniform(-2.5, 2.5))))
    return out


if __name__ == "__main__":      # smoke test: D:/Blender/blender.exe -b --factory-startup -P palms.py
    make_templates(force=True)
    for i, k in enumerate(("fan", "fan2", "date")): place(k, i * 10.0, 0, 0)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "palms_test.blend"))
