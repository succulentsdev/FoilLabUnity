"""Manchester Grand Hyatt (Harbor + Seaport towers) as a real Blender model.
Run: D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P ArtSource/blend/sandiego-waterfront/grand-hyatt/build_grand_hyatt.py
Registration (anchors, headings, footprints, heights) is lifted from Tools/VenueBake/sandiego_heroes/hyatt.py so the model lands where the old hero was.
Tower frames: local x along heading (compass bearing), y to its left, z up from the local ground (DEM). Everything is merged per material."""
import sys, os, math, random
MYDIR = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(MYDIR))
import bpy, bmesh
from mathutils import Vector
from sd_common import *

ID = "grand-hyatt"
TEX = os.path.join(MYDIR, "textures")
PREV = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\grand-hyatt"
HARBOR = (32.709632, -117.167941, 33.0)
SEAPORT = (32.710440, -117.168768, 32.0)
ANCHOR = Anchor((HARBOR[0] + SEAPORT[0]) / 2, (HARBOR[1] + SEAPORT[1]) / 2)
SK = -5.0
TILE = 4.0

# ---------------------------------------------------------------------------------------------------------------- materials
def mat(name, tex=None, color=(0.5, 0.5, 0.5), rough=0.6, metal=0.0, spec=None):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if spec is not None and "Specular IOR Level" in b.inputs: b.inputs["Specular IOR Level"].default_value = spec
    if tex:
        t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(TEX, tex + ".png")); t.image.colorspace_settings.name = "sRGB"
        m.node_tree.links.new(t.outputs["Color"], b.inputs["Base Color"])
    else:
        b.inputs["Base Color"].default_value = (*color, 1)
    return m

MATS = {
    "precast": mat("hyatt_precast", "precast", rough=0.8, metal=0.0),
    "glass": mat("hyatt_glass", "glass", rough=0.10, metal=0.5, spec=0.9),
    "crown": mat("hyatt_crownglass", "glass_crown", rough=0.08, metal=0.3, spec=0.9),
    "copper": mat("hyatt_copper", "copper", rough=0.5, metal=0.15),
    "concrete": mat("hyatt_concrete", "concrete", rough=0.9),
    "stone": mat("hyatt_stone", "stone", rough=0.75),
    "metal": mat("hyatt_metal", None, (0.05, 0.05, 0.055), rough=0.45, metal=0.6),
    "fabric": mat("hyatt_fabric", None, (0.62, 0.6, 0.55), rough=0.9),
    "pool": mat("hyatt_pool", None, (0.04, 0.32, 0.36), rough=0.05, metal=0.0, spec=1.0),
}

# ---------------------------------------------------------------------------------------------------------------- builder
class MB:
    def __init__(self):
        self.layers = {}                 # (mat, layer) -> (bm, key->vert)
        self.T = lambda p: p             # tower local -> world
        self.sx = self.sy = 1.0          # slab frame flip (180 deg half turn)
        self.tris = 0
    def pre(self, p): return (self.sx * p[0], self.sy * p[1], p[2])
    def _bm(self, m, layer):
        k = (m, layer)
        if k not in self.layers:
            bm = bmesh.new(); bm.loops.layers.uv.new("UVMap"); self.layers[k] = (bm, {})
        return self.layers[k]
    def add(self, m, pts, hint=None, uv=None, layer="m"):
        P = [self.pre(p) for p in pts]
        n = [0.0, 0.0, 0.0]
        for i in range(len(P)):
            a, b = P[i], P[(i + 1) % len(P)]
            n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
        ln = math.sqrt(n[0] ** 2 + n[1] ** 2 + n[2] ** 2)
        if ln < 1e-8: return
        n = [c / ln for c in n]
        if hint is not None:
            h = self.pre(hint)
            if n[0] * h[0] + n[1] * h[1] + n[2] * h[2] < 0:
                P.reverse(); n = [-c for c in n]
                if uv: uv = uv[::-1]
        if uv is None:
            ax = max(range(3), key=lambda i: abs(n[i]))
            f = {0: lambda p: (p[1], p[2]), 1: lambda p: (p[0], p[2]), 2: lambda p: (p[0], p[1])}[ax]
            uv = [(f(p)[0] / TILE, f(p)[1] / TILE) for p in P]
        bm, vm = self._bm(m, layer)
        vs = []
        for p in P:
            w = self.T(p); k = (round(w[0], 3), round(w[1], 3), round(w[2], 3))
            if k not in vm: vm[k] = bm.verts.new(w)
            vs.append(vm[k])
        if len(set(vs)) < 3: return
        try: f = bm.faces.new(vs)
        except ValueError: return
        for lp, u in zip(f.loops, uv): lp[bm.loops.layers.uv.active].uv = u
        self.tris += len(P) - 2

B = MB()

def box(m, x0, x1, y0, y1, z0, z1, skip=(), layer="m"):
    c = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
    hexa(m, c, skip, layer)

def hexa(m, c, skip=(), layer="m"):
    """c = 4 bottom corners CCW then 4 top corners above them."""
    cen = [sum(p[i] for p in c) / 8 for i in range(3)]
    F = {"bottom": (0, 3, 2, 1), "top": (4, 5, 6, 7), "s0": (0, 1, 5, 4), "s1": (1, 2, 6, 5), "s2": (2, 3, 7, 6), "s3": (3, 0, 4, 7)}
    for k, idx in F.items():
        if k in skip: continue
        pts = [c[i] for i in idx]; fc = [sum(p[j] for p in pts) / 4 - cen[j] for j in range(3)]
        B.add(m, pts, hint=fc, layer=layer)

def beam(m, p0, p1, w, layer="m"):
    d = Vector(p1) - Vector(p0); d.normalize()
    side = d.cross(Vector((0, 0, 1)))
    if side.length < 1e-4: side = Vector((1, 0, 0))
    side.normalize(); up = side.cross(d); up.normalize()
    cs = []
    for p in (p0, p1):
        for s, u in ((-1, -1), (1, -1), (1, 1), (-1, 1)): cs.append(tuple(Vector(p) + side * (s * w / 2) + up * (u * w / 2)))
    hexa(m, cs, (), layer)

def edge_box(m, A, Bp, z0, z1, d0, d1, u0=0.0, u1=None, layer="m", skip=()):
    """Prism along a ring edge A->B (outward normal = t x z), from offset d0 to d1, spanning u0..u1 along the edge."""
    t = Vector((Bp[0] - A[0], Bp[1] - A[1], 0)); L = t.length; t /= L
    n = Vector((t.y, -t.x, 0)); u1 = L if u1 is None else u1
    P = lambda u, d, z: (A[0] + t.x * u + n.x * d, A[1] + t.y * u + n.y * d, z)
    c = [P(u0, d0, z0), P(u1, d0, z0), P(u1, d1, z0), P(u0, d1, z0), P(u0, d0, z1), P(u1, d0, z1), P(u1, d1, z1), P(u0, d1, z1)]
    hexa(m, c, skip, layer)

def offset_ring(ring, d):
    n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            dx, dy = b[0] - a[0], b[1] - a[1]; l = math.hypot(dx, dy); return (dy / l, -dx / l)
        n1, n2 = nrm(p0, p1), nrm(p1, p2); k = 1 + n1[0] * n2[0] + n1[1] * n2[1]
        out.append((p1[0] + d * (n1[0] + n2[0]) / k, p1[1] + d * (n1[1] + n2[1]) / k))
    return out

def cap(m, ring, z, up=True, layer="m"):
    pts = [(p[0], p[1], z) for p in ring]
    B.add(m, pts, hint=(0, 0, 1 if up else -1), layer=layer)

def parapet(m, ring, z, hgt=0.9, t=0.4, skip=()):
    n = len(ring)
    for i in range(n):
        if i in skip: continue
        edge_box(m, ring[i], ring[(i + 1) % n], z, z + hgt, -t, 0.0, skip=("bottom",))

# ---------------------------------------------------------------------------------------------------------------- facade grid
RNG = random.Random(7)
def facade(A, Bp, v_lo, v_hi, cols, rows, depth=0.24, p=0.18, plain_from=SK, origin_z=0.0, up=None, mat_glass="glass", layer="f", glass=True):
    """Window wall on the edge A->B (outward = t x up). Piers stand proud (p), spandrels at 0, windows recessed (depth) with 4 reveals and a glass pane.
    cols = [(u0,u1)] along the edge, rows = [(v0,v1)] heights in v (z for vertical walls; along `up` for raked ones). `plain_from` fills the base below v_lo."""
    t = Vector((Bp[0] - A[0], Bp[1] - A[1], 0)); L = t.length; t /= L
    upv = Vector((0, 0, 1)) if up is None else Vector(up).normalized()
    n = t.cross(upv); n.normalize()
    base = Vector((A[0], A[1], origin_z))
    P = lambda u, v, d: tuple(base + t * u + upv * v + n * d)
    hn = tuple(n)
    cols = sorted(cols); rows = sorted(rows)
    if plain_from is not None and plain_from < v_lo: B.add(MATS["precast"], [P(0, plain_from, 0), P(L, plain_from, 0), P(L, v_lo, 0), P(0, v_lo, 0)], hint=hn, layer=layer)
    # piers
    edges = [0.0] + [x for c in cols for x in c] + [L]
    for i in range(0, len(edges), 2):
        a, b = edges[i], edges[i + 1]
        if b - a < 1e-3: continue
        B.add(MATS["precast"], [P(a, v_lo, p), P(b, v_lo, p), P(b, v_hi, p), P(a, v_hi, p)], hint=hn, layer=layer)
        for uu, sg in ((a, -1), (b, 1)):
            B.add(MATS["precast"], [P(uu, v_lo, 0), P(uu, v_lo, p), P(uu, v_hi, p), P(uu, v_hi, 0)], hint=tuple(t * sg), layer=layer)
    # spandrels + windows
    segs = []; cur = v_lo
    for (r0, r1) in rows: segs.append((cur, r0)); cur = r1
    segs.append((cur, v_hi))
    ct = tuple(t)
    for (a, b) in cols:
        for (s0, s1) in segs:
            if s1 - s0 > 1e-3: B.add(MATS["precast"], [P(a, s0, 0), P(b, s0, 0), P(b, s1, 0), P(a, s1, 0)], hint=hn, layer=layer)
        for (r0, r1) in rows:
            d = -depth
            B.add(MATS["precast"], [P(a, r0, 0), P(a, r0, d), P(a, r1, d), P(a, r1, 0)], hint=ct, layer=layer)       # left reveal (faces +t)
            B.add(MATS["precast"], [P(b, r0, 0), P(b, r0, d), P(b, r1, d), P(b, r1, 0)], hint=tuple(-t), layer=layer)
            B.add(MATS["precast"], [P(a, r0, 0), P(b, r0, 0), P(b, r0, d), P(a, r0, d)], hint=tuple(upv), layer=layer)   # sill (faces up)
            B.add(MATS["precast"], [P(a, r1, 0), P(b, r1, 0), P(b, r1, d), P(a, r1, d)], hint=tuple(-upv), layer=layer)  # head (faces down)
            if glass:
                cell = RNG.randrange(16); cx, cy = cell % 4, cell // 4
                uv = [((cx + .04) / 4, (cy + .04) / 4), ((cx + .96) / 4, (cy + .04) / 4), ((cx + .96) / 4, (cy + .96) / 4), ((cx + .04) / 4, (cy + .96) / 4)]
                B.add(MATS[mat_glass], [P(a, r0, d), P(b, r0, d), P(b, r1, d), P(a, r1, d)], hint=hn, uv=uv, layer="g")

def grid(L, v0, v1, pitch=2.6, width=1.5, u_lo=0.0, u_hi=None, margin=0.0):
    u_hi = L if u_hi is None else u_hi
    span = u_hi - u_lo - 2 * margin; nc = max(1, int(span / pitch)); step = span / nc
    return [(u_lo + margin + (k + .5) * step - width / 2, u_lo + margin + (k + .5) * step + width / 2) for k in range(nc)]

def bays(L, bw=5.6, pier=1.0, u_lo=0.0, u_hi=None, gap=0.5):
    """Paired windows between wider piers: one bay = two windows with a thin mullion, bays separated by `pier`."""
    u_hi = L if u_hi is None else u_hi; nb = max(1, int(round((u_hi - u_lo) / bw))); w = (u_hi - u_lo) / nb; out = []
    for k in range(nb):
        a, b = u_lo + k * w + pier / 2, u_lo + (k + 1) * w - pier / 2
        if b - a < 2.2: out.append((a, b))
        else:
            ww = (b - a - gap) / 2; out += [(a, a + ww), (b - ww, b)]
    return out

def floors(z0, pitch, top, off=0.5, h=2.1):
    out = []; f = 0
    while z0 + f * pitch + off + h <= top: out.append((z0 + f * pitch + off, z0 + f * pitch + off + h)); f += 1
    return out

# ---------------------------------------------------------------------------------------------------------------- Harbor Tower
def harbor():
    H = 152.0; zc = 124.0; run = 7.6; Hz = H - zc; z0, pitch = 16.4, 3.15
    zA, zC = 12.6, 11.0; ln = math.hypot(Hz, run)
    def slab(sx, xe, xi, yi, yo, vis_in, step_u, nb, lo_out, lo_end, lo_in, lo_step, sid):
        B.sx = B.sy = sx
        Lo, Le = xi - xe, yo - yi
        pre = "precast"
        # --- outer long face (u=0 at xi), windows for fe, 5 m blank pylon at the end
        fe = Lo - 5.0
        bcols = [c for k in range(nb) for c in bays(Lo, bw=99, pier=0.0, u_lo=k * fe / nb + 0.9, u_hi=(k + 1) * fe / nb - 0.9, gap=0.55)]
        low = [(1.0 + 0.0, 4.6), (5.6, 9.2)] if lo_out < 1 else []
        rows = [r for r in low] + floors(z0, pitch, zc - 0.9)
        rows = [r for r in rows if r[0] >= lo_out + 0.5]
        facade((xi, yo), (xe, yo), lo_out, zc, bcols, rows)
        # --- end face (u = yo - y)
        us = 6.9
        rowsE = [r for r in ([(1.0, 4.6), (5.6, 9.2)] + floors(z0, pitch, zc - 0.9)) if r[0] >= lo_end + 0.5]
        facade((xe, yo), (xe, yi), lo_end, zc, [(us - 0.6, us + 0.6)], rowsE)
        # end face above the crown base: plain trapezoid corner, then a rectangle with the big opening
        P = lambda y, z: (xe, y, z)
        B.add(MATS[pre], [P(yo, zc), P(yi, zc), P(yi, H), P(yo - run, H)], hint=(-1, 0, 0), layer="f")
        facade((xe, yo - run), (xe, yi), zc, H, [(us + 1.3 - run, us + 5.5 - run)], [(H - 14.0, H - 7.0)], p=0.3)
        # --- inner long face and step face: plain punched grid
        rowsI = [r for r in floors(z0, pitch, H - 3.0 - 0.0) if r[0] >= lo_in + 0.5 and r[1] <= zc - 0.9]
        facade((xe, yi), (xe + vis_in, yi), lo_in, zc, bays(vis_in, bw=5.6), rowsI)
        rowsS = [r for r in floors(z0, pitch, zc - 0.9) if r[0] >= lo_step + 0.5]
        facade((xi, yi + step_u), (xi, yo), lo_step, zc, bays(Le - step_u, bw=5.6), rowsS)
        # inner faces above the crown base up to the roof (visible past the other slab): plain
        B.add(MATS[pre], [(xe, yi, zc), (xe + vis_in, yi, zc), (xe + vis_in, yi, H), (xe, yi, H)], hint=(0, -1, 0), layer="f")
        B.add(MATS[pre], [(xi, yi + step_u, zc), (xi, yo, zc), (xi, yo - run, H), (xi, yi + step_u, H)], hint=(1, 0, 0), layer="f")
        # --- raked crown on the outer face: windowed lower part, pale glass band on top, sand fins at the bay boundaries
        up = (0, -run / ln, Hz / ln); fvis = fe
        zr0 = 0.0
        crown_rows = [(1.0 + 3.26 * k, 1.0 + 3.26 * k + 2.0) for k in range(5)]
        facade((xi, yo), (xe, yo), 0.0, ln * 0.62, bcols, crown_rows, origin_z=zc, up=up, plain_from=None, p=0.15, depth=0.28)
        # glazed crown cap
        t = Vector((-1, 0, 0)); upv = Vector(up); nn = t.cross(upv)
        Pc = lambda u, v, d=0.0: (xi - u + nn.x * d, yo + nn.y * d - run / ln * v + 0.0 * 0, zc + Hz / ln * v + nn.z * d)
        for k in range(int(fe / 2.4)):
            a, b = 0.15 + k * fe / int(fe / 2.4), 0.15 + (k + 1) * fe / int(fe / 2.4) - 0.15
            B.add(MATS["crown"], [Pc(a, ln * 0.64, -0.2), Pc(b, ln * 0.64, -0.2), Pc(b, ln * 0.985, -0.2), Pc(a, ln * 0.985, -0.2)], hint=tuple(nn), uv=[(0, 0), (1, 0), (1, 1), (0, 1)], layer="g")
        # raked plain pylon part + solid band between windows and glass + top cap
        for (ua, ub) in ((fe, Lo),):
            B.add(MATS[pre], [Pc(ua, 0), Pc(ub, 0), Pc(ub, ln), Pc(ua, ln)], hint=tuple(nn), layer="f")
        B.add(MATS[pre], [Pc(0, ln * 0.62), Pc(fe, ln * 0.62), Pc(fe, ln * 0.64), Pc(0, ln * 0.64)], hint=tuple(nn), layer="f")
        B.add(MATS[pre], [Pc(0, ln * 0.985), Pc(fe, ln * 0.985), Pc(fe, ln), Pc(0, ln)], hint=tuple(nn), layer="f")
        # fins
        for k in range(nb + 1):
            uc = k * fe / nb; u0 = max(0.0, uc - 0.8); u1 = u0 + 1.6
            dout = 2.8
            q = lambda u, v, d: Pc(u, v, d)
            a0, a1, b0, b1, c0, c1 = q(u0, 0, 0), q(u1, 0, 0), q(u0, 0, dout), q(u1, 0, dout), q(u0, ln * 0.9, 0), q(u1, ln * 0.9, 0)
            B.add(MATS[pre], [b0, b1, c1, c0], hint=(0, 1, 0.6)); B.add(MATS[pre], [a0, a1, b1, b0], hint=(0, 1, -1))
            B.add(MATS[pre], [a0, b0, c0], hint=(1, 0, 0)); B.add(MATS[pre], [a1, b1, c1], hint=(-1, 0, 0))
            box(MATS[pre], xi - u1, xi - u0, yo - 0.0, yo + 0.65, SK + 3, zc, skip=("bottom",))    # pilaster below
        # ledge where the crown starts, end-pylon ledges
        edge_box(MATS[pre], (xi, yo), (xe, yo), zc - 0.55, zc, 0, 1.0, skip=("s0",))
        # roof: cap + parapet + plant
        ring = [(xe, yi), (xi, yi), (xi, yo - run), (xe, yo - run)]
        cap(MATS["concrete"], ring, H)
        for i in (0, 1, 3): edge_box(MATS["concrete"], ring[i], ring[(i + 1) % 4], H, H + 0.9, -0.4, 0.0, skip=("bottom",))
        xm = (xe + xi) / 2
        box(MATS["concrete"], xm - 8, xm + 8, yi + 1.8, yi + 7.4, H, H + 3.3); box(MATS["metal"], xm - 8.4, xm + 8.4, yi + 1.4, yi + 7.8, H + 3.3, H + 4.5)
        box(MATS["concrete"], xi - 9.5, xi - 4.5, yi + 2.4, yi + 6.8, H, H + 6.4)
        box(MATS["metal"], xm + 5, xm + 9, yi + 1.6, yi + 3.4, H, H + 2.0)
        mx, my = xi - 7.0, yi + 4.6
        beam(MATS["metal"], (mx, my, H + 6.4), (mx, my, H + 17.0), 0.18)
        beam(MATS["metal"], (mx - .8, my, H + 12.0), (mx + .8, my, H + 12.0), 0.1)
    # slab 1 (SSW, bay side) and slab 2 (NNE, half-turned frame)
    slab(1, -34.4, 7.0, -3.4, 14.3, 22.7, 6.6, 6, zA, SK, zC, zA, 1)
    slab(-1, -34.4, 11.7, -3.2, 14.3, 27.4, 6.6, 7, zC, zA, zA, zC, 2)
    B.sx = B.sy = 1
    # ---- podium: A ballroom block under the pool deck (bay side), B lobby, C street wing, D block
    ringA = [(-41.5, 14.3), (41.5, 14.3), (41.5, 22.2), (-41.5, 22.2)]
    ringC = [(-36.0, -22.2), (34.4, -22.2), (34.4, -14.3), (-11.7, -14.3), (-11.7, -3.4), (-36.0, -3.4)]
    ringD = [(34.4, -22.2), (41.5, -22.2), (41.5, 14.3), (7.0, 14.3), (7.0, 3.2), (34.4, 3.2)]
    pm = MATS["precast"]
    bands = [(1.2, 4.4), (5.4, 8.6)]
    # A: bay face with six arched ballroom windows
    arched_wall((41.5, 22.2), (-41.5, 22.2), zA)
    facade((-41.5, 22.2), (-41.5, 14.3), SK, zA - 1.4, grid(7.9, 0, 0, pitch=2.8, width=1.7, margin=0.6), [(1.2, 4.6), (5.8, 9.4)], plain_from=SK)
    facade((41.5, 14.3), (41.5, 22.2), SK, zA - 1.4, grid(7.9, 0, 0, pitch=2.8, width=1.7, margin=0.6), [(1.2, 4.6), (5.8, 9.4)], plain_from=SK)
    for (A_, B_) in (((41.5, 22.2), (-41.5, 22.2)), ((-41.5, 22.2), (-41.5, 14.3)), ((41.5, 14.3), (41.5, 22.2))):
        edge_box(MATS["stone"], A_, B_, zA - 1.4, zA - 0.6, 0, 0.5, skip=("s0",))            # cornice course
        edge_box(MATS["stone"], A_, B_, 0.0, 1.0, 0, 0.35)                                      # water table
    cap(MATS["stone"], ringA, zA)
    # glass balustrade round the deck edge (bay face + SSW end), stone coping, posts
    for (A_, B_) in (((41.5, 22.2), (-41.5, 22.2)), ((-41.5, 22.2), (-41.5, 14.3))):
        L_ = math.hypot(B_[0] - A_[0], B_[1] - A_[1])
        t = Vector((B_[0] - A_[0], B_[1] - A_[1], 0)) / L_; n = Vector((t.y, -t.x, 0))
        Pg = lambda u, z, d: (A_[0] + t.x * u + n.x * d, A_[1] + t.y * u + n.y * d, z)
        B.add(MATS["glass"], [Pg(0.3, zA + .05, -.35), Pg(L_ - 0.3, zA + .05, -.35), Pg(L_ - 0.3, zA + 1.1, -.35), Pg(0.3, zA + 1.1, -.35)], hint=tuple(n), uv=[(0, 0), (.25, 0), (.25, .25), (0, .25)], layer="g")
        B.add(MATS["glass"], [Pg(0.3, zA + .05, -.35), Pg(L_ - 0.3, zA + .05, -.35), Pg(L_ - 0.3, zA + 1.1, -.35), Pg(0.3, zA + 1.1, -.35)], hint=tuple(-n), uv=[(0, 0), (.25, 0), (.25, .25), (0, .25)], layer="g")
        edge_box(MATS["stone"], A_, B_, zA + 1.05, zA + 1.25, -0.55, -0.1)
        for i in range(int(L_ / 6.5) + 1):
            u = 0.45 + (L_ - 0.9) * i / max(1, int(L_ / 6.5)); edge_box(MATS["metal"], A_, B_, zA, zA + 1.25, -0.55, -0.15, u0=u - .08, u1=u + .08)
    # pool on the deck, umbrellas, planters
    box(MATS["stone"], -27, 1, 16.4, 20.5, zA, zA + 0.3)
    cap(MATS["pool"], [(-26.5, 16.9), (0.5, 16.9), (0.5, 20.0), (-26.5, 20.0)], zA + 0.34)
    for x in (-24.0, -18.0, -12.0, -6.0, -1.5):
        beam(MATS["metal"], (x, 21.0, zA), (x, 21.0, zA + 3.0), 0.07)
        c = (x, 21.0, zA + 3.4)
        for (p0, p1) in (((x - 1.5, 19.5), (x + 1.5, 19.5)), ((x + 1.5, 19.5), (x + 1.5, 22.5)), ((x + 1.5, 22.5), (x - 1.5, 22.5)), ((x - 1.5, 22.5), (x - 1.5, 19.5))):
            B.add(MATS["fabric"], [(p0[0], p0[1], zA + 2.8), (p1[0], p1[1], zA + 2.8), c], hint=(0, 0, 1))
    for x in (-22.0, -8.0, 8.0): box(MATS["stone"], x - 1.2, x + 1.2, 21.3, 22.0, zA, zA + 0.7)
    # B lobby projection (glazed under a fascia)
    box(MATS["precast"], -41.5, -34.4, -4.6, 3.4, SK, 9.0, skip=("bottom", "s1", "top", "s3"), layer="f")
    cap(MATS["concrete"], [(-41.5, -4.6), (-34.4, -4.6), (-34.4, 3.4), (-41.5, 3.4)], 9.0)
    facade((-41.5, 3.4), (-41.5, -4.6), 0.3, 6.6, [(0.5, 7.5)], [(0.8, 6.0)], p=0.4, depth=0.45, plain_from=SK)
    for u in (0.5, 2.5, 4.5, 6.5, 7.5):
        pass
    box(MATS["concrete"], -43.3, -41.5, -5.2, 4.0, 6.2, 6.9); box(MATS["precast"], -43.4, -41.4, -5.3, 4.1, 6.9, 7.5)
    for y in (-4.4, -1.4, 1.6, 3.4): box(MATS["precast"], -43.2, -42.6, y - 0.3, y + 0.3, SK + 3, 6.2, skip=("bottom",))
    # C street wing (visible SSW end + south edge) and D east end
    facade((-36.0, -3.4), (-36.0, -22.2), SK, zC - 0.9, grid(18.8, 0, 0, pitch=2.8, margin=0.6), [(1.2, 4.4), (5.4, 8.6)])
    facade((-36.0, -22.2), (34.4, -22.2), SK, zC - 0.9, grid(70.4, 0, 0, pitch=2.8, margin=0.8), [(1.2, 4.4), (5.4, 8.6)])
    facade((41.5, -22.2), (41.5, 14.3), SK, zA - 1.4, grid(36.5, 0, 0, pitch=2.8, margin=0.6), [(1.2, 4.4), (5.4, 8.6)])
    facade((34.4, -22.2), (41.5, -22.2), SK, zA - 1.4, grid(7.1, 0, 0, pitch=2.8, margin=0.4), [(1.2, 4.4), (5.4, 8.6)])
    cap(MATS["concrete"], ringC, zC); cap(MATS["concrete"], ringD, zA)
    for (A_, B_) in (((-36.0, -3.4), (-36.0, -22.2)), ((-36.0, -22.2), (34.4, -22.2))): edge_box(MATS["stone"], A_, B_, zC - 0.9, zC - 0.35, 0, 0.45, skip=("s0",))
    for (A_, B_) in (((41.5, -22.2), (41.5, 14.3)), ((34.4, -22.2), (41.5, -22.2))): edge_box(MATS["stone"], A_, B_, zA - 0.9, zA - 0.35, 0, 0.45, skip=("s0",))
    parapet(MATS["concrete"], ringC, zC, skip=(2, 3, 4, 5)); parapet(MATS["concrete"], ringD, zA, skip=(2, 3, 4, 5))
    box(MATS["concrete"], 12, 22, -21, -16.5, zC, zC + 3.6); box(MATS["metal"], 11.7, 22.3, -21.3, -16.2, zC + 3.6, zC + 4.5)

def arched_wall(Ap, Bp, zA):
    """Ballroom face: six round-headed windows (recessed with reveals and glass), stone surrounds, wall carried round the arches."""
    t = Vector((Bp[0] - Ap[0], Bp[1] - Ap[1], 0)); L = t.length; t /= L; n = Vector((t.y, -t.x, 0)); hn = tuple(n)
    P = lambda u, z, d=0.0: (Ap[0] + t.x * u + n.x * d, Ap[1] + t.y * u + n.y * d, z)
    pm = MATS["precast"]; zt = zA - 1.4; sp = 8.4; rx, rz = 3.4, 2.2; z_sill = 2.4; dp = 0.45
    ucs = [9.0 + k * 13.0 for k in range(6)]
    cur = 0.0
    seg = lambda a, b, z0, z1, d=0.0: B.add(pm, [P(a, z0, d), P(b, z0, d), P(b, z1, d), P(a, z1, d)], hint=hn, layer="f")
    for uc in ucs:
        seg(cur, uc - rx, SK, zt); cur = uc + rx                           # pier between arches, full height
        seg(uc - rx, uc + rx, SK, z_sill)                                  # below the sill
        N = 10
        arc = [(uc + rx * math.cos(math.pi * j / N), sp + rz * math.sin(math.pi * j / N)) for j in range(N + 1)]  # from +u side to -u side
        for j in range(N):                                                 # wall above the arch
            (ua, za), (ub, zb) = arc[j], arc[j + 1]
            B.add(pm, [P(ua, za), P(ub, zb), P(ub, zt), P(ua, zt)], hint=hn, layer="f")
        # reveals + glass
        B.add(pm, [P(uc - rx, z_sill), P(uc - rx, z_sill, -dp), P(uc - rx, sp, -dp), P(uc - rx, sp, 0)], hint=tuple(t), layer="f")
        B.add(pm, [P(uc + rx, z_sill), P(uc + rx, z_sill, -dp), P(uc + rx, sp, -dp), P(uc + rx, sp, 0)], hint=tuple(-t), layer="f")
        B.add(pm, [P(uc - rx, z_sill), P(uc + rx, z_sill), P(uc + rx, z_sill, -dp), P(uc - rx, z_sill, -dp)], hint=(0, 0, 1), layer="f")
        for j in range(N):
            (ua, za), (ub, zb) = arc[j], arc[j + 1]
            B.add(pm, [P(ua, za), P(ua, za, -dp), P(ub, zb, -dp), P(ub, zb)], hint=(0, 0, -1), layer="f")
        gl = [P(uc + rx, z_sill, -dp)] + [P(u, z, -dp) for (u, z) in arc] + [P(uc - rx, z_sill, -dp)]
        B.add(MATS["glass"], gl[::-1], hint=hn, uv=[(0.02 + 0.2 * i / len(gl), 0.5) for i in range(len(gl))][::-1], layer="g")
        # mullions across the glass (metal)
        for k in (-1.13, 1.13): beam(MATS["metal"], P(uc + k, z_sill, -dp + 0.1), P(uc + k, sp + 0.9, -dp + 0.1), 0.14)
        beam(MATS["metal"], P(uc - rx, 5.4, -dp + 0.1), P(uc + rx, 5.4, -dp + 0.1), 0.14)
        # stone surround: arch band + keystone + piers
        for j in range(N):
            (ua, za), (ub, zb) = arc[j], arc[j + 1]
            ex = lambda u, z, k=0.5: (uc + (u - uc) * (1 + k / rx), sp + (z - sp) * (1 + k / rz))
            (oa, ozA), (ob, ozB) = ex(ua, za), ex(ub, zb)
            B.add(MATS["stone"], [P(ua, za, 0.1), P(ub, zb, 0.1), P(ob, ozB, 0.1), P(oa, ozA, 0.1)], hint=hn, layer="m")
        edge_box(MATS["stone"], Ap, Bp, z_sill - 0.4, z_sill, -0.1, 0.5, u0=uc - rx - 0.5, u1=uc + rx + 0.5, skip=("s0",))
        for (ua_, ub_) in ((uc - rx - 0.5, uc - rx), (uc + rx, uc + rx + 0.5)): edge_box(MATS["stone"], Ap, Bp, z_sill - 0.4, sp, -0.1, 0.35, u0=ua_, u1=ub_, skip=("s0",))
        edge_box(MATS["stone"], Ap, Bp, sp + rz + 0.45, sp + rz + 1.2, -0.1, 0.35, u0=uc - 0.45, u1=uc + 0.45)
    seg(cur, L, SK, zt)
    # pilasters on the piers between arches + the one at each end
    for uc in [0.9] + [(ucs[i] + ucs[i + 1]) / 2 for i in range(5)] + [L - 0.9]:
        edge_box(pm, Ap, Bp, 1.0, zt, 0, 0.45, u0=uc - 0.45, u1=uc + 0.45, layer="f")

# ---------------------------------------------------------------------------------------------------------------- Seaport Tower
def seaport():
    H = 136.0; a, b, ch = 37.8, 11.8, 3.0; eave = H - 23.0; z0, pitch = 9.6, 3.0; zB = 17.5
    ring = [(-a, -b), (a - ch, -b), (a, -b + ch), (a, b - ch), (a - ch, b), (-a, b)]
    pm = MATS["precast"]; n = len(ring)
    for i in range(n):
        A_, B_ = ring[i], ring[(i + 1) % n]; L = math.hypot(B_[0] - A_[0], B_[1] - A_[1])
        vlo = SK
        if i in (0, 5): vlo = zB - 0.0 if i == 0 or i == 5 else SK       # south and west faces rise out of the five-storey block
        if i == 5 and False: pass
        low = [(1.0, 4.6), (5.6, 9.2)] if vlo == SK else []
        # the last tower floors: taller loggia bay under the eave
        rows = [r for r in (low + floors(z0, pitch, eave - 7.6)) if r[0] >= vlo + 0.5] + [(eave - 6.2, eave - 2.5)]
        cols_s = bays(L, bw=5.2, pier=1.0) if L > 12 else grid(L, 0, 0, pitch=2.3, width=1.4, margin=0.5)
        facade(A_, B_, vlo, eave - 0.9, cols_s, rows, layer="f", plain_from=(None if vlo > SK else SK))
        # eave detail on every face: string course, corbels, cornice
        edge_box(MATS["stone"], A_, B_, eave - 7.5, eave - 6.8, 0, 0.9, skip=("s0",))
        edge_box(MATS["precast"], A_, B_, eave - 0.9, eave + 0.3, 0, 0.95)
        k = int(L / 1.8)
        for j in range(k):
            u = 0.9 + j * 1.8
            if u < L - 0.5: edge_box(MATS["precast"], A_, B_, eave - 2.0, eave - 0.9, 0, 0.7, u0=u - 0.3, u1=u + 0.3)
        edge_box(MATS["stone"], A_, B_, 0.0, 0.9, 0, 0.5) if vlo == SK else None
        edge_box(MATS["stone"], A_, B_, z0 + 11 * pitch - 0.45, z0 + 11 * pitch + 0.45, 0, 0.8, skip=("s0",)) if L > 12 else None
    # hip roof: pale cornice overhang then the green copper hip
    ro = offset_ring(ring, 0.95)
    zb = eave + 0.3; xr = a - 14.0
    top = lambda x: (x, 0.0, H)
    roof = [([ro[4], ro[5], top(-xr), top(xr)]), ([ro[0], ro[1], top(xr), top(-xr)]), [ro[5], ro[0], top(-xr)], [ro[1], ro[2], top(xr)], [ro[2], ro[3], top(xr)], [ro[3], ro[4], top(xr)]]
    cen = (0, 0, zb + 6)
    for f in roof:
        pts = [(p[0], p[1], zb if len(p) == 2 else p[2]) for p in f]
        e0 = Vector(pts[1]) - Vector(pts[0]); e0.normalize()
        nrm = e0.cross(Vector(pts[2]) - Vector(pts[0])); nrm.normalize()
        slope = nrm.cross(e0); slope.normalize()
        if slope.z < 0: slope = -slope
        o = Vector(pts[0]); uv = [(((Vector(p) - o).dot(e0)) / TILE, ((Vector(p) - o).dot(slope)) / TILE) for p in pts]
        B.add(MATS["copper"], pts, hint=(pts[0][0] * 0 + (sum(p[0] for p in pts) / len(pts) - cen[0]), sum(p[1] for p in pts) / len(pts) - cen[1], 1.0), uv=uv, layer="m")
    # hip + ridge caps (pale ribs) and a rib above each pilaster at the eave
    for i, sx in ((0, -1), (5, -1), (1, 1), (2, 1), (3, 1), (4, 1)): beam(pm, (ro[i][0], ro[i][1], zb + 0.1), (sx * xr, 0.0, H), 0.34)
    beam(pm, (-xr, 0, H), (xr, 0, H), 0.4)
    for (A_, B_) in ((ring[4], ring[5]), (ring[0], ring[1])):
        sgn = 1 if A_[1] > 0 else -1
        for k in range(int(2 * a / 5.2)):
            x = -a + 2.6 + k * 5.2 - (0.0)
            if abs(x) < xr - 8:
                y0 = sgn * (b + 0.95); beam(pm, (x, y0, zb + 0.1), (x, sgn * (b + 0.95 - 10.0), zb + (H - zb) * 10.0 / (b + 0.95)), 0.34)
    for x in (-xr, xr): box(MATS["metal"], x - 0.25, x + 0.25, -0.25, 0.25, H - 0.5, H + 2.6)
    beam(MATS["metal"], (xr, 0, H + 2.6), (xr, 0, H + 8.0), 0.12)
    # five-storey block at the SSW end, along the ESE side
    ringB = [(-45.5, -19.5), (20.0, -19.5), (20.0, -b), (-a, -b), (-a, 15.0), (-45.5, 15.0)]
    bandsB = [(1.0, 3.4), (4.4, 6.9), (7.9, 10.4), (11.4, 13.9)]
    for i, (lo, hi) in {0: (SK, zB - 0.9), 1: (SK, zB - 0.9), 4: (SK, zB - 0.9), 5: (SK, zB - 0.9)}.items():
        A_, B_ = ringB[i], ringB[(i + 1) % 6]; L = math.hypot(B_[0] - A_[0], B_[1] - A_[1])
        facade(A_, B_, lo, hi, grid(L, 0, 0, pitch=2.8, width=1.7, margin=0.6), [r for r in [(1.2, 4.2), (5.0, 8.2), (9.0, 12.2), (13.0, 16.2)] if r[1] <= hi], layer="f")
        edge_box(MATS["precast"], A_, B_, zB - 0.9, zB, 0, 0.4, skip=("s0",))
        edge_box(MATS["stone"], A_, B_, 0.0, 0.9, 0, 0.35)
    cap(MATS["concrete"], ringB, zB); parapet(MATS["concrete"], ringB, zB, skip=(2, 3))
    box(MATS["concrete"], -44.3, -39.5, 4.0, 10.5, zB, zB + 3.0); box(MATS["metal"], -44.6, -39.2, 3.7, 10.8, zB + 3.0, zB + 4.0)
    box(MATS["concrete"], 2.0, 12.0, -17.5, -13.5, zB, zB + 2.5)
    # entry canopy on the west face
    box(MATS["concrete"], -46.9, -45.5, -10.5, 4.5, 4.3, 4.9); box(MATS["precast"], -47.0, -45.4, -10.6, 4.6, 4.9, 5.4)
    for y in (-10.0, -3.0, 4.0): box(MATS["precast"], -46.8, -46.2, y - 0.3, y + 0.3, SK + 3, 4.3, skip=("bottom",))

# ---------------------------------------------------------------------------------------------------------------- assemble
def place(spec, fn):
    lat, lon, hd = spec; th = math.radians(hd); ox, oy = ANCHOR.xy(lat, lon); wet, zg = dem(lat, lon)
    s, c = math.sin(th), math.cos(th)
    B.T = lambda p: (ox + p[0] * s - p[1] * c, oy + p[0] * c + p[1] * s, p[2] + zg)
    fn()

def finish():
    objs = []
    for (m, layer), (bm, _) in B.layers.items():
        if not bm.faces: continue
        me = bpy.data.meshes.new(f"hyatt_{m.name}_{layer}"); bm.to_mesh(me); bm.free()
        me.materials.append(m)
        ob = bpy.data.objects.new(f"hyatt_{m.name}_{layer}", me); bpy.context.scene.collection.objects.link(ob)
        if m.name in ("hyatt_precast", "hyatt_stone", "hyatt_concrete") and layer in ("f", "m"):
            bv = ob.modifiers.new("bevel", "BEVEL"); bv.limit_method = "ANGLE"; bv.angle_limit = math.radians(35)
            bv.width = 0.035 if layer == "f" else 0.07; bv.segments = 1 if layer == "f" else 2
        for p in ob.data.polygons: p.use_smooth = False
        objs.append(ob)
    return objs

if __name__ == "__main__":
    if "--ids" in sys.argv: pass
    place(HARBOR, harbor); place(SEAPORT, seaport)
    objs = finish()
    export(ID, ANCHOR, ["Manchester Grand Hyatt Harbor Tower", "Manchester Grand Hyatt Seaport Tower"], objs, blend_path=os.path.join(MYDIR, "grand_hyatt_master.blend"))
    os.makedirs(PREV, exist_ok=True)
    views = {"w100": ((32.7098, -117.1738), (32.7100, -117.1685), 60, 32), "w300": ((32.7102, -117.1775), (32.7100, -117.1685), 60, 32),
             "sw100": ((32.7080, -117.1730), (32.7100, -117.1685), 60, 32),
             "c_harbor": ((32.7098, -117.1738), (32.7096, -117.1679), 100, 85), "c_seaport": ((32.7098, -117.1738), (32.7104, -117.1688), 100, 85),
             "c_crown": ((32.7098, -117.1738), (32.7096, -117.1679), 135, 110), "c_pod": ((32.7098, -117.1738), (32.7099, -117.1684), 20, 85)}
    only = [a for a in sys.argv if a in views]
    for name, (cam, look, h, lens) in views.items():
        if only and name not in only: continue
        preview(ANCHOR, cam, look, os.path.join(PREV, name + ".png"), look_h=h, lens=lens)
