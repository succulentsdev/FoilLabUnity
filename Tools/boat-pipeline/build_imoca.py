"""Procedural foiling IMOCA 60 (bpy). 1 unit = 1 m, +X bow, -X stern, +Y port, Z = 0 static waterline.

Run:  blender -b --python scripts/boat-pipeline/build_imoca.py
  or  bash scripts/boat-pipeline/bpy_blender.sh --python scripts/boat-pipeline/build_imoca.py
Writes build/imoca.blend, build/imoca_sheet.blend (clay colours for render sheets) and
assets/imoca.glb (+Y up), copied to assets/models/boats/imoca/ for the sim.

Sources (v1): IMOCA class gauge (boatnews.com "decoding an IMOCA"): hull 18.28 m, 20.12 m with
bowsprit, beam 5.85 m, draft 4.50 m, air draft 29 m, keel cant 38 deg each side, foil rake 5 deg,
two rudders, mast rake 2-6 deg. Profile and appendage stations from the gauge side plan and the
Hugo Boss general arrangement (sailonline.org boathouse sheet). Hull shape is a generic modern
foiler: full rounded bow, hard chine, flat wide aft sections, near full-beam transom.
"""
import math, os
import bpy
import numpy as np

# Unity-port copy of foil-lab's build_imoca.py (the website repo is left alone). Output goes to FOILLAB_BOAT_OUT (default <this repo>/Temp/imoca-build):
# imoca.glb, imoca.blend. Copy imoca.glb to Assets/StreamingAssets/boats/imoca/model.glb to use it.
ROOT = os.environ.get("FOILLAB_BOAT_OUT") or os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "Temp", "imoca-build"))
SLUG = "imoca"

# ---------------------------------------------------------------- principal dimensions
LOA = 18.28
X_STERN, X_BOW = -LOA / 2, LOA / 2
N_STATIONS = 120
BOW_ROUND = 0.55                 # planform rounds off over the last BOW_ROUND m (crisp scow nose)
BOW_SQ = 2.6                     # superellipse exponent: >2 keeps the scow corners tight, not bulbous
CROWN = 0.28                     # turtleback deck camber at the centreline

# Bottom centreline z(x): flat run aft, banana rocker forward, rising to meet the deck at the stem
KEEL = [(-9.14, -0.12), (-6.0, -0.30), (-2.5, -0.40), (0.5, -0.38), (3.0, -0.26), (5.0, -0.05),
        (6.5, 0.12), (7.7, 0.36), (8.5, 0.60), (8.8, 0.78), (9.0, 1.00), (9.14, 1.32)]   # forefoot curls up into the stem
# Sheer (deck edge) z(x)
SHEER = [(-9.14, 1.43), (-6.0, 1.55), (-2.0, 1.68), (2.0, 1.78), (5.0, 1.87), (7.5, 1.97), (9.14, 2.05)]   # taut, near-straight forward
# Half-breadth at the chine = max beam (5.7 m); topsides tumble home above it
HB = [(-9.14, 2.45), (-6.5, 2.78), (-3.0, 2.85), (0.0, 2.80), (2.5, 2.58), (4.5, 2.20), (6.5, 1.72),
      (7.8, 1.30), (8.6, 0.98), (9.14, 0.80)]             # forward quarter tapered in
TUMBLE = [(-9.14, 0.18), (-3.0, 0.30), (4.0, 0.30), (9.14, 0.15)]
Z_CHINE = [(-9.14, 0.20), (-5.0, 0.24), (0.0, 0.32), (4.0, 0.48), (6.5, 0.70), (8.0, 0.98), (8.8, 1.24), (9.14, 1.52)]
# Bottom shape exponent: high = flat floor turning hard into the chine, low = V
P_BOTTOM = [(-9.14, 3.2), (-3.0, 3.0), (2.0, 2.5), (5.5, 1.8), (8.0, 1.4), (9.14, 1.3)]

# Cockpit recess (open to the transom) and coachroof
X_ROOF_AFT = -6.9                # coachroof's open aft end
X_COCKPIT = -5.1                 # cockpit recess front wall, deep inside the coachroof shelter
Z_BOOT = 0.08                    # antifouling line just above the static waterline
COCKPIT_DEPTH = 0.45
COCKPIT_HALF = 1.58
X_ROOF_TOE = -1.25               # coachroof fairs into the deck just aft of the mast step

# Appendage / rig stations
X_FOIL = -0.10                   # foil exits just ahead of the mast
X_MAST = -0.75                   # stepped on deck, clear of the windscreen
X_KEEL = -1.60
X_PINTLE = -9.30                 # rudder axis, just aft of the transom
Y_RUDDER = 1.55
Z_PINTLE = 0.55
RUDDER_SPLAY = math.radians(12)
MAST_LEN = 27.3
MAST_RAKE = math.radians(4.0)
DRAFT = 4.50
BOWSPRIT = 2.00
GOOSENECK = 0.80                 # boom height above the mast step (just clears the coachroof)


def interp(table, x):
    xs, ys = zip(*table)
    xs, ys = np.array(xs, float), np.array(ys, float)
    x = float(np.clip(x, xs[0], xs[-1]))
    h = np.diff(xs); d = np.diff(ys) / h
    m = np.zeros_like(ys)
    for k in range(1, len(xs) - 1):
        if d[k - 1] * d[k] > 0:
            w1, w2 = 2 * h[k] + h[k - 1], h[k] + 2 * h[k - 1]
            m[k] = (w1 + w2) / (w1 / d[k - 1] + w2 / d[k])
    m[0], m[-1] = d[0], d[-1]
    k = int(np.clip(np.searchsorted(xs, x) - 1, 0, len(xs) - 2))
    t = (x - xs[k]) / h[k]
    h00, h10, h01, h11 = 2*t**3 - 3*t**2 + 1, t**3 - 2*t**2 + t, -2*t**3 + 3*t**2, t**3 - t**2
    return float(h00*ys[k] + h10*h[k]*m[k] + h01*ys[k+1] + h11*h[k]*m[k+1])


# ---------------------------------------------------------------- mesh helpers
def new_obj(name, verts, faces, uvs=None, mats=None, mat_idx=None, parent=None, sharp_deg=38):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(map(float, v)) for v in verts], [], faces)
    me.validate()
    if uvs is not None:
        uvl = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                uvl.data[li].uv = uvs[me.loops[li].vertex_index]
    for m in (mats or []):
        me.materials.append(m)
    if mat_idx is not None:
        for p, mi in zip(me.polygons, mat_idx):
            p.material_index = mi
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(sharp_deg))
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if parent:
        ob.parent = parent
    return ob


def loft(rings, close_ring=True, cap_start=True, cap_end=True, u_vals=None):
    nr, n = len(rings), len(rings[0])
    verts, uvs, faces, fv = [], [], [], []
    for i, r in enumerate(rings):
        u = u_vals[i] if u_vals is not None else i / (nr - 1)
        for j, p in enumerate(r):
            verts.append(tuple(p)); uvs.append((u, j / n))
    seg = n if close_ring else n - 1
    for i in range(nr - 1):
        for j in range(seg):
            a, b = i * n + j, i * n + (j + 1) % n
            faces.append((a, b, b + n, a + n)); fv.append(j)
    for cap, i, flip in ((cap_start, 0, True), (cap_end, nr - 1, False)):
        if cap == "ngon":
            ring = [i * n + j for j in range(n)]
            faces.append(tuple(ring[::-1]) if flip else tuple(ring)); fv.append(-1)
        elif cap:
            c = len(verts)
            verts.append(tuple(np.array(rings[i]).mean(axis=0)))
            uvs.append((0.0 if i == 0 else 1.0, 0.5))
            for j in range(n):
                a, b = i * n + j, i * n + (j + 1) % n
                faces.append((c, b, a) if flip else (c, a, b)); fv.append(-1)
    return verts, faces, uvs, fv


def material(name, rgb, rough=0.5, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1.0)
    if rough < 0.15 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = 0.6       # satin/gloss composite clear-coat
    return m


def naca(n=14, t=0.12):
    """Closed symmetric section, unit chord, x 0 (LE) .. 1 (TE): list of (x, y)."""
    xs = [(1 - math.cos(math.pi * k / n)) / 2 for k in range(n + 1)]
    yt = [5 * t * (0.2969 * math.sqrt(x) - 0.1260 * x - 0.3516 * x**2 + 0.2843 * x**3 - 0.1036 * x**4) for x in xs]
    upper = [(x, y) for x, y in zip(xs, yt)][::-1]            # TE -> LE
    lower = [(x, -y) for x, y in zip(xs, yt)][1:-1]           # LE -> TE (no duplicates)
    return upper + lower


def smooth_path(ctrl, per_seg=8):
    """Catmull-Rom through control points."""
    P = [np.array(p, float) for p in ctrl]
    P = [2 * P[0] - P[1]] + P + [2 * P[-1] - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for k in range(per_seg):
            t = k / per_seg
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2*p0 - 5*p1 + 4*p2 - p3) * t**2 + (-p0 + 3*p1 - 3*p2 + p3) * t**3))
    out.append(P[-2])
    return out


def sweep(path, chords, thick, chord_dir=(1, 0, 0), le_frac=0.3, n=14, cap=True):
    """Sweep a NACA section along path; chord stays as close to chord_dir as the path allows."""
    secs = [naca(n, t) for t in thick] if hasattr(thick, "__len__") else [naca(n, thick)] * len(path)
    D = np.array(chord_dir, float)
    rings = []
    for i, p in enumerate(path):
        sec = secs[i]
        a = path[max(i - 1, 0)]; b = path[min(i + 1, len(path) - 1)]
        T = np.array(b) - np.array(a); T /= np.linalg.norm(T)
        Dp = D - D.dot(T) * T; Dp /= np.linalg.norm(Dp)
        N = np.cross(T, Dp)
        c = chords[i]
        rings.append([np.array(p) + Dp * (le_frac - x) * c + N * y * c for x, y in sec])
    return loft(rings, cap_start=cap, cap_end=cap)


def tube(p0, p1, r0, r1=None, n=12):
    r1 = r0 if r1 is None else r1
    p0, p1 = np.array(p0, float), np.array(p1, float)
    T = p1 - p0; T /= np.linalg.norm(T)
    U = np.cross(T, [0, 0, 1]) if abs(T[2]) < 0.9 else np.cross(T, [1, 0, 0])
    U /= np.linalg.norm(U); V = np.cross(T, U)
    rings = []
    for p, r in ((p0, r0), (p1, r1)):
        rings.append([p + r * (math.cos(2 * math.pi * k / n) * U + math.sin(2 * math.pi * k / n) * V) for k in range(n)])
    return loft(rings)


def merge(parts):
    v, f, uv, mi = [], [], [], []
    for (pv, pf, puv, _), m in parts:
        off = len(v); v += pv; uv += puv
        f += [tuple(i + off for i in face) for face in pf]; mi += [m] * len(pf)
    return v, f, uv, mi


# ---------------------------------------------------------------- livery (2048 PNG, packed into the glb)
NAVY, CYAN, YELLOW, WHITE, ORANGE = (17, 28, 45), (0, 180, 229), (245, 183, 0), (246, 247, 248), (255, 69, 0)


def livery_v(n):
    """Per-column V: topsides (sheer -> chine) get most of the texture, the boot band a little, the rest a sliver."""
    w = []
    for j in range(n - 1):
        if 9 <= j < 9 + NT or n - 9 - NT <= j < n - 9:
            w.append(1.0)
        elif 9 + NT <= j < 9 + NT + K1 or n - 9 - NT - K1 <= j < n - 9 - NT:
            w.append(0.12)
        else:
            w.append(0.008)
    V = np.concatenate([[0.0], np.cumsum(w)]); V /= V[-1]
    return V


def livery_rgb(X, Z, H):
    """Bold diagonal racing blocks on one hull side. X along the hull (m), Z height (m), H 0 chine .. 1 sheer.
    Block edges lean aft at the top (d = x + 1.3 z), so the colours read as speed."""
    d = X + 1.3 * Z
    img = np.empty(X.shape + (3,), np.uint8); img[:] = WHITE
    def paint(mask, c):
        img[mask] = c
    paint(d < 4.2, NAVY)                                   # deep anthracite aft two-thirds
    paint((d >= 4.2) & (d < 6.45), CYAN)                   # big electric-cyan block amidships
    paint((d >= 6.70) & (d < 7.60), YELLOW)                # racing-yellow slash ahead of it
    e = X - 2.2 * Z                                        # crossing family for the geometric shards
    paint((d < 4.2) & (e > -3.6) & (H > 0.55) & (d > 1.4), WHITE)     # white shard cut into the navy
    paint((d < 1.4) & (d >= 0.95) & (H > 0.30), CYAN)                 # cyan and yellow pinstripes aft
    paint((d < 0.75) & (d >= 0.55) & (H > 0.30), YELLOW)
    paint((d < -4.6) & (d >= -5.3) & (H > 0.20), CYAN)                # cyan slash by the transom
    paint((H < 0.13) & (d < 9.6), NAVY)                    # navy boot-top band along the chine
    paint(d > 10.25, ORANGE)                               # safety-orange bow tip
    return img


def make_livery(path, n, size=2048, ss=2):
    """Paint the livery straight into the hull's UV space and save a PNG."""
    N = size * ss
    V = livery_v(n)
    v = 1 - (np.arange(N) + 0.5) / N                       # PIL row 0 is the top of the image (v = 1)
    xs = X_STERN + (np.arange(N) + 0.5) / N * LOA
    j = np.clip(np.searchsorted(V, v, side="right") - 1, 0, n - 2)
    jf = j + (v - V[j]) / np.maximum(V[j + 1] - V[j], 1e-9)
    t = np.full(N, -1.0)
    port = (jf >= 9) & (jf <= 9 + NT); stbd = (jf >= n - 9 - NT) & (jf <= n - 9)
    t[port] = (jf[port] - 9) / NT; t[stbd] = (n - 9 - jf[stbd]) / NT
    zs = np.array([interp(SHEER, x) for x in xs]); zc = np.array([interp(Z_CHINE, x) for x in xs])
    T = np.clip(t, 0, 1)[:, None]
    Z = zs[None, :] + (zc - zs)[None, :] * T
    X = np.broadcast_to(xs[None, :], Z.shape)
    img = livery_rgb(X, Z, 1 - T)
    boot = (jf > 9 + NT) & (jf < n - 9 - NT)               # chine and bottom (forefoot above the boot line)
    img[boot] = NAVY                                       # chine, boot band and scow forefoot in navy
    other = (t < 0) & ~boot
    img[other] = WHITE
    from PIL import Image
    Image.fromarray(img, "RGB").resize((size, size), Image.LANCZOS).save(path, optimize=True)
    return path


def livery_material(m, png):
    """Glossy marine paint (roughness 0.15, clearcoat 0.8) driven by the packed livery texture."""
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    img = bpy.data.images.load(png)
    img.pack()
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img; tex.interpolation = 'Linear'
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.15
    if "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = 0.8
        bsdf.inputs["Coat Roughness"].default_value = 0.05


# ---------------------------------------------------------------- hull
NT, NB, K1 = 7, 18, 8                     # topside / bottom points per half-section (deck: 9); K1 above the boot line


def bow_factor(x):
    """Planform rounding over the last BOW_ROUND m: elliptical, so the nose is full and round."""
    x0 = X_BOW - BOW_ROUND
    if x <= x0:
        return 1.0
    return max(max(1 - ((x - x0) / BOW_ROUND) ** BOW_SQ, 0.0) ** (1 / BOW_SQ), 0.025)


def chine_hb(x):
    return interp(HB, x) * bow_factor(x)


def sheer_hb(x):
    return chine_hb(x) - interp(TUMBLE, x) * min(1.0, chine_hb(x) / 1.2)


def cockpit_depth(x):
    """Full depth aft of the coachroof, a steep front wall over 0.1 m, open through the transom."""
    t = (x - (X_COCKPIT - 0.05)) / 0.10   # front wall of the recess, inside the shelter
    return COCKPIT_DEPTH * (1 - min(max(t, 0.0), 1.0))


def crown(x, y):
    ys = sheer_hb(x)
    return CROWN * min(1.0, ys / 1.4) * (1 - min(abs(y) / ys, 1.0) ** 2)


def deck_z(x, y=0.0):
    return interp(SHEER, x) + crown(x, y)


def half_section(x):
    """Port half polyline from deck centre to bottom centreline: (points, deck flags)."""
    zk, zs, zc = interp(KEEL, x), interp(SHEER, x), interp(Z_CHINE, x)
    yc, ys = chine_hb(x), sheer_hb(x)
    tumble = yc - ys
    p = interp(P_BOTTOM, x)
    dep = cockpit_depth(x)
    sc = min(1.0, ys / 2.55)
    y_in, y_out = (COCKPIT_HALF - 0.14) * sc, COCKPIT_HALF * sc
    pts, deck = [], []
    k = dep / COCKPIT_DEPTH
    z_floor = deck_z(x, y_out) - COCKPIT_DEPTH + 0.05
    for y in np.linspace(0, y_in, 5):                    # flat cockpit floor (on the deck where there is none)
        pts.append((x, y, (1 - k) * deck_z(x, y) + k * z_floor)); deck.append(True)
    co = 0.14 * min(max((X_ROOF_TOE - 0.4 - x) / 1.0, 0.0), 1.0)   # raised side coaming along cockpit/roof
    q = min(max((x - X_STERN) / 1.6, 0.0), 1.0)
    co *= q * q * (3 - 2 * q)                            # faired down to nothing at the transom
    pts.append((x, y_out, deck_z(x, y_out) + co)); deck.append(True)   # top of the cockpit wall
    for y in np.linspace(y_out, ys, 5)[1:-1]:             # side deck
        pts.append((x, y, deck_z(x, y))); deck.append(True)
    for i in range(NT):                                  # topside: sheer -> chine, tumblehome
        t = i / NT
        pts.append((x, yc - tumble * (1 - t) ** 1.6, zs + (zc - zs) * t)); deck.append(False)
    s_wl = ((Z_BOOT - zk) / (zc - zk)) ** (1 / p) if zk < Z_BOOT < zc else 0.55
    for i in range(K1):                                  # bottom: hard chine -> boot line
        u = (1 - math.cos(math.pi * i / K1)) / 2
        s_ = 1 - (1 - s_wl) * u
        pts.append((x, yc * s_, zk + (zc - zk) * s_ ** p)); deck.append(False)
    for i in range(NB + 1 - K1):                         # boot line -> centreline
        u = (1 - math.cos(math.pi * i / (NB - K1))) / 2
        s_ = s_wl * (1 - u)
        pts.append((x, yc * s_, zk + (zc - zk) * s_ ** p)); deck.append(False)
    return pts, deck


def full_section(x):
    half, deck = half_section(x)
    mirror = [(px, -py, pz) for px, py, pz in half[1:-1]][::-1]
    return half + mirror, deck + deck[1:-1][::-1]


def build_hull(mats, parent):
    # stations packed toward the bow, where the rocker and the round nose change fastest
    xb = X_BOW - 1.6
    xs = [X_STERN + (xb - X_STERN) * (0.6 * t + 0.4 * (1 - (1 - t) ** 1.8)) for t in np.linspace(0, 1, N_STATIONS)]
    xs += [xb + 1.6 * math.sin(0.5 * math.pi * t) ** 0.7 for t in np.linspace(0, 1, 34)[1:]]   # fine nose
    rings, flags = [], None
    for x in xs:
        r, flags = full_section(x)
        rings.append(r)
    u = [(xx - X_STERN) / LOA for xx in xs]
    v, f, uv, fv = loft(rings, cap_start="ngon", cap_end="ngon", u_vals=u)
    n = len(rings[0])
    j_boot = 9 + NT + K1
    V = livery_v(n)
    uv = [(uu, V[k % n]) for k, (uu, _) in enumerate(uv)]
    mi = []
    for face, j in zip(f, fv):
        if j < 0:                                         # transom navy, bow nose cap orange
            mi.append(5 if sum(v[k][0] for k in face) / len(face) > 0 else 4); continue
        jj = min(j, n - 1 - j)                            # port-side column of this strip
        cx = sum(v[k][0] for k in face) / len(face); cz = sum(v[k][2] for k in face) / len(face)
        if flags[j] or flags[(j + 1) % n]:
            # ocean-racer deck: charcoal non-skid over every lane inboard of the sheer strip, in alternating panels (1.6 m long, offset
            # between the centre and the outboard lanes); the outermost strip along the edge stays white gloss like the topsides
            if jj <= 7 and cx < X_BOW - 0.7:
                mi.append(2)
            else:
                mi.append(1)
        else:
            mi.append(3 if (jj >= j_boot and cz < Z_BOOT + 0.02) else 0)
    ob = new_obj("Hull", v, f, uv, [mats["livery"], mats["deck"], mats["grip"], mats["antifoul"],
                                    mats["navy"], mats["hivis"], mats["grip2"]], mi,
                 parent=parent, sharp_deg=62)
    # crisp sheer and hard chine (and cockpit wall top) as explicit sharp edges; the rest smooth
    me = ob.data
    crisp = {9, 16, n - 9, n - 16, 5, n - 5}
    for e in me.edges:
        a, b = e.vertices
        if a // n != b // n and a % n == b % n and a % n in crisp:
            e.use_edge_sharp = True
    wn = ob.modifiers.new("WeightedNormals", 'WEIGHTED_NORMAL')
    wn.keep_sharp = True
    return ob


def build_coachroof(mats, parent):
    """Long low cockpit tunnel: sits on the cambered deck, wrap-around tinted glass with dark mullions,
    open aft end forming a deep shelter over the forward cockpit."""
    x0, x1 = X_ROOF_AFT, X_ROOF_TOE
    n_up, e_side, e_top = 41, 0.30, 0.22
    xs = np.linspace(x0, x1, 96)
    angs = np.linspace(0, math.pi, n_up)

    def prof(x):
        s_ = (x - x0) / (x1 - x0)
        if s_ < 0.50:                                      # aft edge 0.15 m lower, rising to the crown
            q = min(s_ / 0.38, 1.0)
            h = 0.65 + 0.12 * q * q * (3 - 2 * q)
            wb = 1.88 - 0.22 * (s_ / 0.50)
        else:
            k = (s_ - 0.50) / 0.50
            h = 0.77 * 0.5 * (1 + math.cos(math.pi * k))
            wb = 0.60 + 1.06 * 0.5 * (1 + math.cos(math.pi * k))
        return s_, h, min(wb, sheer_hb(x) - 0.45)

    def pt(x, a, h, wb, inner):
        ca, sa = math.cos(a), max(math.sin(a), 0.0)
        frac = sa ** e_top
        w = wb - 0.40 * h * frac - (0.12 if inner else 0.0)     # sides tapered in toward the roof
        hh = max(h - 0.10, 0.0) if inner else h
        y = w * math.copysign(abs(ca) ** e_side, ca)
        return (x, y, deck_z(x, y) + hh * frac)

    outer, meta = [], []
    for x in xs:
        s_, h, wb = prof(x)
        ring = [(x, wb, deck_z(x, wb) - 0.09)] + [pt(x, a, h, wb, False) for a in angs] + [(x, -wb, deck_z(x, -wb) - 0.09)]
        outer.append(ring); meta.append((s_, h))
    v, f, uv, fv = loft(outer, close_ring=False, cap_start=False, cap_end=False)
    nr = n_up + 2
    mi = []
    for fi, j in enumerate(fv):
        i = fi // (nr - 1)
        s_, h = meta[i]
        if j == 0 or j == nr - 2:
            mi.append(0); continue
        a = math.pi * (j - 0.5) / (n_up - 1)
        frac = math.sin(a) ** e_top
        win = False
        if 0.42 < frac < 0.88 and 0.10 < s_ < 0.84 and h > 0.18:
            win = abs(math.cos(a)) > 0.45 or s_ > 0.60
        if win and (i % 16 == 10 or 0.40 < abs(math.cos(a)) < 0.50):
            mi.append(2)                                   # mullions and windscreen pillars
        else:
            mi.append(1 if win else 0)
    # recess the glazing: a vertex whose surrounding faces are all panes sinks 3 cm toward the cabin axis, so each pane sits in a bevelled reveal inside its gasket and mullions
    sunk = 0
    for i in range(1, nrow_ := len(xs) - 1):
        for k in range(1, nr - 1):
            nb = [(i - 1, k - 1), (i - 1, k), (i, k - 1), (i, k)]
            if all(0 <= a_ < nrow_ and 0 <= b_ < nr - 1 and mi[a_ * (nr - 1) + b_] == 1 for a_, b_ in nb):
                x_, y_, z_ = v[i * nr + k]
                zc = deck_z(x_, 0) + 0.35
                d_ = np.array([0.0, -y_, zc - z_]); d_ /= max(np.linalg.norm(d_), 1e-9)
                v[i * nr + k] = (x_, y_ + 0.03 * d_[1], z_ + 0.03 * d_[2]); sunk += 1
    # black rubber gasket frames: a bead along every edge where a glazed pane meets anything else (the white mullions, the dome)
    nf = nr - 1
    nrow = len(xs) - 1
    def mat_at(i, j): return mi[i * nf + j] if 0 <= i < nrow and 0 <= j < nf else -1
    gask = []
    for i in range(nrow):
        for j in range(nf):
            if mi[i * nf + j] != 1: continue
            for (di, dj, e0, e1) in ((0, -1, (i, j), (i + 1, j)), (0, 1, (i, j + 1), (i + 1, j + 1)), (-1, 0, (i, j), (i, j + 1)), (1, 0, (i + 1, j), (i + 1, j + 1))):
                if mat_at(i + di, j + dj) == 1: continue
                a, b = np.array(v[e0[0] * nr + e0[1]]), np.array(v[e1[0] * nr + e1[1]])
                gask.append(tube(a + np.array([0, 0, 0.004]), b + np.array([0, 0, 0.004]), 0.0085, n=5))
    for (pv, pf, puv, _) in gask:
        off_ = len(v); v += pv; uv += puv
        f += [tuple(k + off_ for k in face) for face in pf]; mi += [4] * len(pf)
    # inner skin of the shelter, joined to the outer skin by a lip at the open aft end
    xi = [x for x in xs if x <= X_COCKPIT] or [xs[0], xs[1]]
    inner = []
    for x in xi:
        _, h, wb = prof(x)
        inner.append([pt(x, a, h, wb, True) for a in angs])
    iv, iff, iuv, _ = loft(inner, close_ring=False, cap_start=False, cap_end=False)
    off = len(v)
    v += iv; uv += iuv
    f += [tuple(k + off for k in face[::-1]) for face in iff]; mi += [3] * len(iff)
    for j in range(n_up - 1):                              # lip round the opening
        f.append((1 + j, 1 + j + 1, off + j + 1, off + j)); mi.append(0)
    last = off + (len(inner) - 1) * n_up
    f.append(tuple(last + j for j in range(n_up))); mi.append(3)   # back wall of the shelter
    return new_obj("Coachroof", v, f, uv, [mats["cabin"], mats["window"], mats["cabin"], mats["shelter"], mats["rubber"]], mi,
                   parent=parent)


def cockpit_floor_z(x):
    y_out = COCKPIT_HALF * min(1.0, sheer_hb(x) / 2.55)
    return deck_z(x, y_out) - COCKPIT_DEPTH + 0.05


def build_cockpit_gear(mats, parent):
    """Carbon grinder pedestal and four matte-black winches in the recessed cockpit."""
    parts = []
    xp = X_ROOF_AFT - 0.55
    zf = cockpit_floor_z(xp)
    parts.append((tube((xp, 0, zf), (xp, 0, zf + 0.78), 0.10, 0.08), 0))
    parts.append((tube((xp, -0.16, zf + 0.84), (xp, 0.16, zf + 0.84), 0.07), 0))      # gearbox head
    for sd in (1, -1):
        parts.append((tube((xp, sd * 0.16, zf + 0.84), (xp, sd * 0.30, zf + 0.84), 0.02), 0))
        parts.append((tube((xp, sd * 0.30, zf + 0.84), (xp - 0.18, sd * 0.30, zf + 0.98), 0.018), 0))
        parts.append((tube((xp - 0.18, sd * 0.30, zf + 0.98), (xp - 0.18, sd * 0.42, zf + 0.98), 0.02), 0))
    for xw in (X_ROOF_AFT - 0.20, X_ROOF_AFT - 1.45):
        y_in = (COCKPIT_HALF - 0.14) * min(1.0, sheer_hb(xw) / 2.55)
        zf = cockpit_floor_z(xw)
        for sd in (1, -1):
            c = (xw, sd * (y_in - 0.22), zf)
            parts.append((tube(c, (c[0], c[1], zf + 0.20), 0.15, 0.12, n=18), 1))
            parts.append((tube((c[0], c[1], zf + 0.20), (c[0], c[1], zf + 0.27), 0.09, 0.08, n=14), 1))
    v, f, uv, mi = merge(parts)
    return new_obj("CockpitGear", v, f, uv, [mats["hardware"], mats["winch"]], mi, parent=parent, sharp_deg=50)


# ---------------------------------------------------------------- appendages
def build_keel(mats, parent):
    """Canting keel: cant axis along X on the hull centreline; NACA 0012 fin, torpedo bulb."""
    zk = interp(KEEL, X_KEEL)
    pivot_z = zk + 0.35
    R = 0.25
    fin_len = DRAFT + pivot_z - R                         # fin ends on the bulb centreline
    path = smooth_path([(0.0, 0, 0.30), (-0.03, 0, -1.2), (-0.09, 0, -fin_len * 0.65), (-0.14, 0, -fin_len)], 6)
    t = np.linspace(0, 1, len(path))
    fin = sweep(path, list(0.82 - 0.20 * t), 0.12, le_frac=0.38, n=18)
    L = 3.4
    nose_x = -0.14 + 0.35 * 0.65 + 1.05                   # bulb nose 1.05 m ahead of the fin LE at the tip
    rings = []
    for k in range(1, 48):
        s_ = k / 48
        if s_ < 0.28:
            r = R * math.sqrt(1 - (1 - s_ / 0.28) ** 2)     # elliptical nose
        else:
            q = (s_ - 0.28) / 0.72
            r = R * (1 - q ** 2.2) ** 0.85                # long taper to a fine tail
        r = max(r, 0.012)
        rings.append([(nose_x - L * s_, r * math.cos(2 * math.pi * j / 24), -fin_len + r * math.sin(2 * math.pi * j / 24))
                      for j in range(24)])
    bulb = loft(rings)
    v, f, uv, mi = merge([(fin, 0), (bulb, 0)])
    ob = new_obj("Pivot_Keel", v, f, uv, [mats["hivis"]], mi, parent=parent, sharp_deg=60)
    ob.location = (X_KEEL, 0, pivot_z)
    return ob


def build_rudder(name, side, mats, parent):
    """Transom-hung kick-up rudder: origin on the pintle axis, blade hangs aft of the axis."""
    path = smooth_path([(0, 0, 0.42), (0, 0, -0.6), (0.02, 0, -1.8), (0.05, 0, -2.75)], 6)
    t = np.linspace(0, 1, len(path))
    ch = []
    for tt in t:
        c = 0.42 - 0.06 * tt
        if tt > 0.88:
            c *= math.sqrt(max(1 - ((tt - 0.88) / 0.12) ** 2, 0.08))
        ch.append(c)
    blade = sweep(path, ch, 0.18, le_frac=0.15, n=16)          # NACA 0018
    cpath = [(0, 0, z) for z in np.linspace(-0.28, 0.56, 6)]
    cas = sweep(cpath, [0.56] * 6, 0.22, le_frac=0.21, n=16)    # carbon kick-up cassette, encloses the blade
    head = tube((0.03, 0, 0.56), (0.03, 0, 0.66), 0.07)            # rudder stock head for the tie-rod
    v, f, uv, mi = merge([(blade, 0), (cas, 1), (head, 1)])
    ob = new_obj(name, v, f, uv, [mats["hivis"], mats["hardware"]], mi, parent=parent, sharp_deg=60)
    ob.location = (X_PINTLE, side * Y_RUDDER, Z_PINTLE)
    ob.rotation_euler = (side * RUDDER_SPLAY, 0, 0)       # tip angled outboard
    return ob


def foil_exit(side):
    zs, zc = interp(SHEER, X_FOIL), interp(Z_CHINE, X_FOIL)
    yc, ys = chine_hb(X_FOIL), sheer_hb(X_FOIL)
    t = 0.72                                              # low on the topside, just above the chine
    y = yc - (yc - ys) * (1 - t) ** 1.6
    return (X_FOIL, side * (y + 0.01), zs + (zc - zs) * t)


FOIL_A0 = math.radians(-68)          # leaves the hull heading steeply down and outboard
FOIL_A1 = math.radians(84)           # tip rises almost vertically toward sheer height
FOIL_LEN = 6.20                      # arc length outside the hull
FOIL_TC = 0.90                       # curvature spread over the first 90 %: one continuous wide sweep
FOIL_SWEEP = 0.55                    # tip sits this far aft of the exit


def foil_path(side):
    """(x, y, z) offsets from the hull exit: inboard case, then one continuous sweeping C/J arc whose
    curvature rises and falls smoothly (no straight shaft, no tight hook). ~3.4 m outboard."""
    N = 64
    s_ = np.linspace(0, FOIL_LEN, N)
    t = s_ / FOIL_LEN
    w = np.where(t < FOIL_TC, np.sin(np.pi * np.clip(t / FOIL_TC, 0, 1)), 0.0)
    cw = np.concatenate([[0], np.cumsum((w[1:] + w[:-1]) / 2 * np.diff(s_))]); cw /= cw[-1]
    th = FOIL_A0 + (FOIL_A1 - FOIL_A0) * cw
    mid = (th[1:] + th[:-1]) / 2
    oy = np.concatenate([[0], np.cumsum(np.cos(mid) * np.diff(s_))])
    oz = np.concatenate([[0], np.cumsum(np.sin(mid) * np.diff(s_))])
    c0, s0 = math.cos(FOIL_A0), math.sin(FOIL_A0)
    pts = [(o * c0, o * s0, 0.0) for o in np.linspace(-0.55, 0, 4)[:-1]]     # inside the foil case
    pts += [(y, z, tt) for y, z, tt in zip(oy, oz, t)]
    return [(-FOIL_SWEEP * tt ** 1.5, side * y, z) for y, z, tt in pts], [tt for _, _, tt in pts]


def build_foil(name, side, mats, parent):
    path, t = foil_path(side)
    ch, th = [], []
    for tt in t:
        if tt < 0.35:
            c = 0.62
        elif tt < 0.75:
            c = 0.62 - 0.14 * (tt - 0.35) / 0.40
        else:
            c = 0.48 - 0.20 * (tt - 0.75) / 0.25                     # sleek taper into the tall tip
        if tt > 0.96:
            c *= math.sqrt(max(1 - ((tt - 0.96) / 0.04) ** 2, 0.08))
        ch.append(c); th.append(0.24 - 0.08 * tt)          # NACA 0024 at the root -> 0016 at the tip
    v, f, uv, _ = sweep(path, ch, th, le_frac=0.35, n=18)
    ob = new_obj(name, v, f, uv, [mats["foil"]], parent=parent, sharp_deg=60)
    ob.location = foil_exit(side)
    return ob


def topside_pt(x, t, side, out=0.0):
    zs, zc = interp(SHEER, x), interp(Z_CHINE, x)
    yc, ys = chine_hb(x), sheer_hb(x)
    return (x, side * (yc - (yc - ys) * (1 - t) ** 1.6 + out), zs + (zc - zs) * t)


def build_foil_slots(mats, parent):
    """Flush dark-trimmed slots in the topsides where the foils pass through the hull."""
    parts = []
    L, H, t0 = 0.46, 0.15, 0.72
    for side in (1, -1):
        rings = []
        for u in np.linspace(-L, L, 15):
            hv = H * max(1 - (u / L) ** 4, 0.0) ** 0.5 + 0.004
            x = X_FOIL + u
            ht = interp(SHEER, x) - interp(Z_CHINE, x)
            rings.append([topside_pt(x, min(t0 + vv / ht, 0.99), side, 0.008) for vv in np.linspace(-hv, hv, 5)])
        parts.append((loft(rings, close_ring=False, cap_start=False, cap_end=False), 0))
    v, f, uv, mi = merge(parts)
    return new_obj("FoilSlots", v, f, uv, [mats["hardware"]], mi, parent=parent, sharp_deg=80)


# ---------------------------------------------------------------- rig and deck gear
def build_mast(mats, parent):
    path = [(0, 0, z) for z in np.linspace(-0.3, MAST_LEN, 30)]
    t = np.linspace(0, 1, len(path))
    ch = [0.62 if tt < 0.65 else 0.62 - 0.27 * ((tt - 0.65) / 0.35) ** 1.3 for tt in t]
    v, f, uv, _ = sweep(path, ch, 0.34, le_frac=0.25)
    step_z = deck_z(X_MAST)
    ob = new_obj("Pivot_Mast", v, f, uv, [mats["hardware"]], parent=parent)
    ob.location = (X_MAST, 0, step_z)
    ob.rotation_euler = (0, -MAST_RAKE, 0)
    # boom: tapered rounded-rectangle carbon section, gooseneck fitting, vang down to the mast base
    gz = GOOSENECK
    L = 7.6
    rings = []
    for k in range(16):
        s = k / 15
        hgt = 0.34 - 0.16 * s; wid = 0.12 - 0.03 * s
        ring = []
        for a in np.linspace(0, 2 * math.pi, 20, endpoint=False):
            ca, sa = math.cos(a), math.sin(a)
            ring.append((-0.42 - L * s, wid * math.copysign(abs(ca) ** 0.35, ca), 0.5 * hgt * math.copysign(abs(sa) ** 0.35, sa)))
        rings.append(ring)
    parts = [(loft(rings), 0)]
    box = [(x, y, z) for z in (-0.10, 0.10) for (x, y) in ((-0.20, -0.07), (-0.44, -0.07), (-0.44, 0.07), (-0.20, 0.07))]
    parts.append((loft([box[:4], box[4:]]), 0))                   # gooseneck fitting on the mast's aft face
    ang = MAST_RAKE + math.radians(2.0)                            # boom's tilt relative to the mast
    def mast_to_boom(px, pz):                                      # mast-local (x, z) -> boom-local
        dx, dz = px, pz - gz
        return (dx * math.cos(ang) + dz * math.sin(ang), 0.0, -dx * math.sin(ang) + dz * math.cos(ang))
    parts.append((tube((-2.10, 0, -0.10), mast_to_boom(-0.30, 0.22), 0.035, 0.03), 0))   # vang
    bv, bf, buv, _ = merge(parts)
    boom = new_obj("Pivot_Boom", bv, bf, buv, [mats["hardware"]], parent=ob, sharp_deg=50)
    boom.location = (0, 0, gz)
    boom.rotation_euler = (0, MAST_RAKE + math.radians(2.0), 0)   # boom tip slightly up
    return ob


def build_rigging(mats, mast):
    """Forestay to the bowsprit tip, J2 stay to the stem, shrouds to the outrigger tips. Parented
    to the mast so it follows mast moves; ends are placed from world positions."""
    from mathutils import Vector
    mw = mast.matrix_world.copy()
    inv = mw.inverted()
    def on_mast(h):
        return mw @ Vector((0, 0, h))
    sprit = Vector(sprit_points()[1]) + Vector((-0.05, 0, 0.0))
    stem = Vector((X_BOW - 0.35, 0, deck_z(X_BOW - 0.35) + 0.05))
    stays = [(on_mast(MAST_LEN - 0.4), sprit), (on_mast(MAST_LEN * 0.80), stem)]
    for side in (1, -1):
        stays.append((on_mast(MAST_LEN * 0.86), Vector(outrigger_points(side)[1])))
    parts = [(tube(inv @ a, inv @ b, 0.018), 0) for a, b in stays]
    v, f, uv, mi = merge(parts)
    return new_obj("Rigging", v, f, uv, [mats["hardware"]], mi, parent=mast)


def outrigger_points(side):
    """Hinged bracket on the sheer at the deck edge -> tip ~1 m outboard, swept slightly aft."""
    xr = X_MAST - 0.35
    root = (xr, side * (sheer_hb(xr) - 0.02), interp(SHEER, xr) + 0.06)
    tip = (xr - 0.55, side * (sheer_hb(xr) + 1.05), interp(SHEER, xr) + 0.32)
    return root, tip


def sprit_points():
    z_exit = interp(SHEER, X_BOW) - 0.07                  # exits right at the upper bow deck edge
    return (X_BOW - 1.0, 0, z_exit - 0.02), (X_BOW + BOWSPRIT, 0, z_exit + 0.06)


def build_deck_gear(mats, parent):
    parts = []
    # outriggers: monotype carbon struts that replace spreaders, shroud bases outboard of the deck
    steel = []
    for side in (1, -1):
        root, tip = outrigger_points(side)
        parts.append((tube(root, tip, 0.075, 0.045), 0))
        bx, by, bz = root                                    # hinged bracket bolted to the deck edge
        brk = [(bx + dx, by + side * dy, bz + dz) for dz in (-0.08, 0.05)
               for (dx, dy) in ((-0.12, -0.10), (0.12, -0.10), (0.12, 0.06), (-0.12, 0.06))]
        parts.append((loft([brk[:4], brk[4:]]), 0))
        for xg in (root[0] + 2.0, root[0] - 2.3):          # fore and aft guy wires back to the deck edge
            steel.append((tube(tip, (xg, side * (sheer_hb(xg) - 0.03), interp(SHEER, xg) + 0.03), 0.008), 1))
    # bowsprit out of the stem, bobstay from its tip down to the forefoot
    root, tip = sprit_points()
    parts.append((tube(root, tip, 0.075, 0.05), 2))                                   # safety-orange sprit
    parts.append((tube(tip, (X_BOW - 0.02, 0, interp(KEEL, X_BOW) + 0.06), 0.016), 0))   # black bobstay to the stem foot
    # pintle brackets from the transom to each cassette, and the tie-rod across the rudder heads
    heads = []
    for side in (1, -1):
        sn, c = math.sin(side * RUDDER_SPLAY), math.cos(side * RUDDER_SPLAY)
        def w(px, pz):                                    # rudder-local (x, 0, z) -> world
            return (X_PINTLE + px, side * Y_RUDDER - pz * sn, Z_PINTLE + pz * c)
        for pz in (-0.10, 0.40):
            parts.append((tube((X_STERN + 0.02, side * Y_RUDDER - pz * sn, Z_PINTLE + pz * c), w(0.12, pz), 0.035), 0))
        heads.append(w(0.03, 0.62))
    parts.append((tube(heads[0], heads[1], 0.022), 0))
    # stainless bow pulpit, low stanchions and twin lifelines along the deck edges
    H = 0.55
    def edge(x, inset=0.07):
        y = sheer_hb(x) - inset
        return y, deck_z(x, y)
    pul = []
    for a in np.linspace(-math.pi / 2, math.pi / 2, 13):         # rail round the bow, inside the deck edge
        x = X_BOW - 0.75 + 0.60 * math.cos(a)
        y, z = edge(x, 0.10)
        pul.append((x, math.sin(a) * min(y, 1.6) / max(abs(math.sin(a)), 1e-6) * abs(math.sin(a)), z + H))
    for p0, p1 in zip(pul, pul[1:]):
        steel.append((tube(p0, p1, 0.016), 1))
    for k in (0, 3, 6, 9, 12):
        x, y, z = pul[k]
        steel.append((tube((x, y, deck_z(x, y)), (x, y, z), 0.016), 1))
    st_x = [X_BOW - 2.6, 6.2, 5.0, 3.8, 2.6, 1.4, 0.2, -1.0, -2.6, -4.6, -6.6, -8.7]
    for side in (1, -1):
        tops_hi, tops_lo = [pul[0 if side < 0 else -1]], []
        for x in st_x:
            y, z = edge(x)
            steel.append((tube((x, side * y, z), (x, side * y, z + H), 0.014), 1))
            tops_hi.append((x, side * y, z + H)); tops_lo.append((x, side * y, z + H * 0.5))
        for line in (tops_hi, tops_lo):
            for p0, p1 in zip(line, line[1:]):
                steel.append((tube(p0, p1, 0.007, n=6), 1))
    v, f, uv, mi = merge(parts + steel)
    return new_obj("DeckGear", v, f, uv, [mats["hardware"], mats["steel"], mats["hivis"]], mi, parent=parent)


# ---------------------------------------------------------------- foredeck detail (reference: an ocean-racing foredeck from above)
def _rr(cx, cy, hl, hw, r, n=5):
    """Rounded-rectangle outline (CCW from above) as (x, y) points."""
    r = max(min(r, hl - 0.005, hw - 0.005), 0.005)
    pts = []
    for (sx, sy, a0) in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
        for k in range(n):
            a = math.radians(a0 + 90 * k / (n - 1))
            pts.append((cx + sx * (hl - r) + r * math.cos(a), cy + sy * (hw - r) + r * math.sin(a)))
    return pts


def _ring(cx, cy, hl, hw, e, dz, r=0.07):
    return [(x, y, deck_z(x, y) + dz) for x, y in _rr(cx, cy, hl - e, hw - e, max(r - e, 0.012))]


def _norm2(P, i):
    d = P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]
    d = d / max(np.linalg.norm(d), 1e-9)
    return -d[1], d[0]


def _ribbon(pts_xy, width, dz, off=0.0):
    """A flat strip of the given width following a polyline on the deck, dz above it, optionally shifted sideways by off."""
    P = [np.array(p, float) for p in pts_xy]
    rings = []
    for i, p in enumerate(P):
        nx, ny = _norm2(P, i)
        c = (p[0] + nx * off, p[1] + ny * off)
        a = (c[0] + nx * width / 2, c[1] + ny * width / 2); b = (c[0] - nx * width / 2, c[1] - ny * width / 2)
        rings.append([(a[0], a[1], deck_z(*a) + dz), (b[0], b[1], deck_z(*b) + dz)])
    return loft(rings, close_ring=False, cap_start=False, cap_end=False)


def _strap(pts_xy, width, thick, dz):
    """A flat webbing strap with real thickness, lying slightly proud of the deck."""
    P = [np.array(p, float) for p in pts_xy]
    rings = []
    for i, p in enumerate(P):
        nx, ny = _norm2(P, i)
        a = (p[0] + nx * width / 2, p[1] + ny * width / 2); b = (p[0] - nx * width / 2, p[1] - ny * width / 2)
        za, zb = deck_z(*a) + dz, deck_z(*b) + dz
        rings.append([(a[0], a[1], za), (a[0] * 0.94 + p[0] * 0.06, a[1] * 0.94 + p[1] * 0.06, za + thick), (b[0] * 0.94 + p[0] * 0.06, b[1] * 0.94 + p[1] * 0.06, zb + thick), (b[0], b[1], zb)])
    return loft(rings, cap_start="ngon", cap_end="ngon")


def _box(cx, cy, hl, hw, h, z0=None, dz=0.0, rot=0.0):
    z0 = deck_z(cx, cy) + dz if z0 is None else z0
    c, s = math.cos(rot), math.sin(rot)
    def P(dx, dy, z): return (cx + dx * c - dy * s, cy + dx * s + dy * c, z)
    r = [[P(-hl, -hw, z0), P(hl, -hw, z0), P(hl, hw, z0), P(-hl, hw, z0)],
         [P(-hl, -hw, z0 + h), P(hl, -hw, z0 + h), P(hl, hw, z0 + h), P(-hl, hw, z0 + h)]]
    return loft(r)


def _smooth(ctrl, per=10):
    """Catmull-Rom through 2D control points."""
    P = [np.array(c, float) for c in ctrl]
    P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for t in np.linspace(0, 1, per, endpoint=False):
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(P[-2])
    return [tuple(p) for p in out]


def _ellipse_ring(cx, cy, a, b, z, n=28):
    return [(cx + a * math.cos(t), cy + b * math.sin(t), z) for t in np.linspace(0, 2 * math.pi, n, endpoint=False)]


def _vol(part):
    v = np.array(part[0], float); s = 0.0
    for f in part[1]:
        for k in range(1, len(f) - 1):
            s += np.dot(v[f[0]], np.cross(v[f[k]], v[f[k + 1]]))
    return s


def _outward(part):
    """Make a closed solid's faces wind outward (flip if its signed volume is negative)."""
    if _vol(part) < 0:
        return (part[0], [tuple(f[::-1]) for f in part[1]], part[2], part[3])
    return part


def _pad(x0, x1, ylo, yhi, sd, h=0.003, ch=0.002, step=0.15, nacross=6):
    """A raised non-skid pad slab h proud of the deck with chamfered edges; ylo(x)/yhi(x) are |y| bounds, sd the side (+1/-1, 0 = symmetric about the centreline)."""
    xs = [x0 + 0.02]
    xx = x0 + 0.02 + step
    while xx < x1 - 0.02 - step * 0.4:
        xs.append(xx); xx += step
    xs.append(x1 - 0.02)
    def sect(x, shrink):
        a, b = ylo(x), yhi(x)
        if sd == 0: a, b = -b, b
        elif sd < 0: a, b = -b, -a
        if b - a < 0.06: return None
        zt = h - (0.002 if shrink else 0.0)
        e = ch if shrink else 0.0
        a2, b2 = a + e, b - e
        ys = np.linspace(a2 + ch, b2 - ch, nacross)
        ring = [(x, a2, deck_z(x, a2) - 0.004), (x, a2, deck_z(x, a2) + zt - ch * 0.6)]
        ring += [(x, y, deck_z(x, y) + zt) for y in ys]
        ring += [(x, b2, deck_z(x, b2) + zt - ch * 0.6), (x, b2, deck_z(x, b2) - 0.004)]
        return ring
    rings = []
    secs = [(xs[0], True)] + [(xs[0] + ch, False)] + [(x, False) for x in xs[1:-1]] + [(xs[-1] - ch, False), (xs[-1], True)]
    for x, sh in secs:
        r = sect(x, sh)
        if r is None:
            if len(rings) >= 3: break
            rings = []; continue
        rings.append(r)
    if len(rings) < 3: return None
    return _outward(loft(rings, cap_start="ngon", cap_end="ngon"))


def _cable(path_xy, r, lifts=None, n=12, base=0.003):
    """A smooth round rope: Catmull-Rom path hugging the deck (resting on the pads), 12 radial segments, smooth normals, UV along its length."""
    pts = [np.array(p, float) for p in path_xy]
    L = np.concatenate([[0], np.cumsum([np.linalg.norm(pts[i + 1] - pts[i]) for i in range(len(pts) - 1)])])
    m = max(int(L[-1] / 0.04), 6)
    ss = np.linspace(0, L[-1], m)
    xy = np.array([[np.interp(s, L, [p[0] for p in pts]), np.interp(s, L, [p[1] for p in pts])] for s in ss])
    z = np.array([deck_z(x, y) + base + r * 0.9 for x, y in xy])
    if lifts:
        for (s0, s1, hh) in lifts:
            mk = (ss >= s0) & (ss <= s1)
            z[mk] += hh * np.sin(np.pi * (ss[mk] - s0) / max(s1 - s0, 1e-6))
    C = np.column_stack([xy, z])
    rings = []
    for i in range(m):
        T = C[min(i + 1, m - 1)] - C[max(i - 1, 0)]; T /= max(np.linalg.norm(T), 1e-9)
        U = np.cross(T, [0, 0, 1.0]); U /= max(np.linalg.norm(U), 1e-9); V = np.cross(T, U)
        rings.append([C[i] + r * (math.cos(2 * math.pi * k / n) * U + math.sin(2 * math.pi * k / n) * V) for k in range(n)])
    return loft(rings, cap_start="ngon", cap_end="ngon", u_vals=list(ss / 0.45))


def _arc_strap(x, y, z0, rad, height, width, thick, n=10):
    """A flat webbing loop (stitched tab) rising from the deck over a padeye and back down, in the x-z plane."""
    path = [(x + rad * math.cos(a), z0 + height * math.sin(a)) for a in np.linspace(math.pi, 0, n)]
    rings = []
    for i, (px, pz) in enumerate(path):
        qx, qz = path[min(i + 1, n - 1)]; wx, wz = path[max(i - 1, 0)]
        tx, tz = qx - wx, qz - wz; l = math.hypot(tx, tz) or 1.0
        nx, nz = -tz / l, tx / l
        a = (px, y - width / 2, pz); b = (px, y + width / 2, pz)
        a2 = (px + nx * thick, y - width / 2, pz + nz * thick); b2 = (px + nx * thick, y + width / 2, pz + nz * thick)
        rings.append([a, b, b2, a2])
    return _outward(loft(rings, cap_start="ngon", cap_end="ngon"))


def _hatch(cx, hl, hw, parts, steel):
    """Flush watertight hatch: bevelled dark carbon coaming with rounded corners, a recessed black gasket groove, a coarse non-skid lid, two oval finger wells
    with stainless T-handle twist latches in raised bezels, and two low hinges on the aft edge."""
    prof = [(0.0, -0.010), (0.0, 0.012), (0.014, 0.030), (0.040, 0.032), (0.052, 0.022), (0.060, 0.010)]        # coaming: chamfered flank, flat top, drop into the gasket groove
    parts.append((loft([_ring(cx, 0, hl + 0.085, hw + 0.085, e, dz, 0.09) for e, dz in prof], cap_start=False, cap_end=False), 0))
    groove = [(0.060, 0.010), (0.066, 0.010)]
    parts.append((loft([_ring(cx, 0, hl + 0.085, hw + 0.085, e, dz, 0.09) for e, dz in groove], cap_start=False, cap_end=False), 9))
    lid = [(0.066, 0.012), (0.074, 0.024), (0.084, 0.030), (0.096, 0.033)]                                        # lid edge rising to the lid face
    parts.append((loft([_ring(cx, 0, hl + 0.085, hw + 0.085, e, dz, 0.09) for e, dz in lid], cap_start=False, cap_end="ngon"), 7))
    for sy in (-1, 1):
        x, y = cx + hl - 0.02, sy * hw * 0.52
        z = deck_z(x, y) + 0.0335
        well = [(x + 0.060 * math.cos(t), y + 0.036 * math.sin(t), z) for t in np.linspace(0, 2 * math.pi, 22, endpoint=False)]
        parts.append((loft([well, [(p[0], p[1], p[2] + 0.0005) for p in well]], cap_start=False, cap_end="ngon"), 9))         # dark oval finger well
        for t0, t1 in zip(range(22), list(range(1, 22)) + [0]):                                                         # raised stainless bezel round it
            steel.append((tube((well[t0][0], well[t0][1], z + 0.001), (well[t1][0], well[t1][1], z + 0.001), 0.0035, n=5), 1))
        steel.append((tube((x, y, z), (x, y, z + 0.014), 0.011, n=12), 1))                                               # T-latch stem
        steel.append((_box(x, y, 0.034, 0.0075, 0.007, z0=z + 0.014, rot=math.radians(30 * sy)), 1))                      # T bar
        xh = cx - hl - 0.03
        yh = sy * hw * 0.6
        steel.append((_box(xh, yh, 0.030, 0.026, 0.016, z0=deck_z(xh, yh) + 0.022), 1))                                  # hinge leaf on the coaming
        steel.append((tube((xh - 0.03, yh, deck_z(xh, yh) + 0.040), (xh + 0.03, yh, deck_z(xh, yh) + 0.040), 0.008, n=8), 1))   # hinge barrel


def _dring(x, y, steel, parts, sd):
    """Chunky stainless folding D-ring padeye on a bolted rectangular baseplate, with a shackle through it and a stitched webbing loop folded round the bar."""
    z = deck_z(x, y) + 0.003
    steel.append((_box(x, y, 0.040, 0.026, 0.006, z0=z - 0.001), 1))                                            # baseplate
    for bx in (-0.028, 0.028):
        for by in (-0.016, 0.016):
            steel.append((tube((x + bx, y + by, z + 0.005), (x + bx, y + by, z + 0.0095), 0.0048, n=8), 1))      # bolt heads
    steel.append((tube((x - 0.013, y, z + 0.010), (x + 0.013, y, z + 0.010), 0.011, n=10), 1))                # folding hinge pin block
    loop = [(x, y + 0.034 * math.cos(a), z + 0.016 + 0.040 * math.sin(a)) for a in np.linspace(0, math.pi, 11)]
    for p0, p1 in zip(loop, loop[1:]):
        steel.append((tube(p0, p1, 0.0068, n=8), 1))
    steel.append((tube(loop[0], loop[-1], 0.0068, n=8), 1))
    sh = [(x, y + 0.021 * math.cos(a), z + 0.040 + 0.020 * math.sin(a)) for a in np.linspace(math.pi, 2 * math.pi, 8)]
    for p0, p1 in zip(sh, sh[1:]):
        steel.append((tube(p0, p1, 0.0045, n=6), 1))
    steel.append((tube((x - 0.014, y - 0.021, z + 0.040), (x + 0.014, y - 0.021, z + 0.040), 0.0048, n=6), 1))      # shackle pin
    parts.append((_arc_strap(x, y, z - 0.004, 0.030, 0.050, 0.036, 0.0035), 3))                                  # webbing loop


def _hood(sd, x0, x1, y0, parts, steel):
    """A low contoured satin-carbon line hood: faired profile flaring into a bolted flange base, open bell mouths at both ends with a recessed dark throat so the
    ropes visibly enter and leave it."""
    b = 0.003
    def hw(x):
        s = (x - x0) / (x1 - x0); return 0.075 + 0.026 * math.sin(math.pi * s) ** 0.6
    def hh(x):
        s = (x - x0) / (x1 - x0); return 0.036 + 0.040 * math.sin(math.pi * s) ** 0.7
    xs = np.linspace(x0, x1, 34)
    ang = np.linspace(0, math.pi, 15)
    rings = [[(x, sd * y0 + hw(x) * math.cos(a), deck_z(x, sd * y0 + hw(x) * math.cos(a)) + b + hh(x) * math.sin(a) ** 0.85 - 0.004) for a in ang] for x in xs]
    parts.append((loft(rings, close_ring=False, cap_start=False, cap_end=False), 0))
    fl = [[(x, sd * y0 + (hw(x) + 0.032) * s, deck_z(x, sd * y0 + (hw(x) + 0.032) * s) + b + 0.003) for s in (-1, 1)] for x in xs]
    parts.append((loft(fl, close_ring=False, cap_start=False, cap_end=False), 0))                                 # flange apron
    for k, x in enumerate(np.arange(x0 + 0.12, x1 - 0.1, 0.30)):
        for s in (-1, 1):
            y = sd * y0 + (hw(x) + 0.020) * s
            steel.append((tube((x, y, deck_z(x, y) + b + 0.002), (x, y, deck_z(x, y) + b + 0.0085), 0.0065, n=8), 1))   # flange bolt heads
    for xe, d in ((x0, 1), (x1, -1)):
        ring = rings[0] if d == 1 else rings[-1]
        throat = [(p[0] + d * 0.09, sd * y0 + (p[1] - sd * y0) * 0.80, deck_z(p[0], p[1]) + b + (p[2] - deck_z(p[0], p[1]) - b) * 0.75) for p in ring]
        parts.append((loft([ring, throat], close_ring=False, cap_start=False, cap_end="ngon"), 9))
        for p0, p1 in zip(ring, ring[1:]):
            parts.append((tube((p0[0], p0[1], p0[2] + 0.001), (p1[0], p1[1], p1[2] + 0.001), 0.0055, n=6), 2))


def build_deck_detail(mats, parent):
    """Foredeck in two physical layers: the satin-carbon structural deck (the Hull's own deck strips) and raised, chamfered coarse non-skid pad slabs that leave a
    wide central corridor and asymmetric outboard pads separated by carbon seam channels. On top: bevelled hatches, shackled padeyes on woven jacklines, smooth
    braided-look ropes, contoured carbon hoods, fairleads, netting, mast collar, solar glass and coachroof fittings."""
    parts, steel = [], []
    # M: 0 carbon, 1 steel, 2 carbon, 3 webbing, 4 net, 5 solar glass, 6 cell lines, 7 coarse pad, 8 bubble, 9 black gap, 10 rope grey, 11 rope rust
    def edge_y(x, off): return max(sheer_hb(x) - off, 0.2)
    # --- layer 2: raised non-skid pads (corridor: wide, few breaks; outboard: different breaks each side, so it never reads as a grid)
    corr = (-0.15, 1.60, 3.55, 6.15, 7.60)
    for a, b in zip(corr, corr[1:]):
        p = _pad(a, b, lambda x: 0.0, lambda x: min(0.52, sheer_hb(x) - 0.40), 0)
        if p: parts.append((p, 7))
    for sd, br in ((1, (-0.15, 2.00, 4.30, 6.50)), (-1, (-0.15, 1.20, 3.40, 5.60, 6.90))):
        for a, b in zip(br, br[1:]):
            p = _pad(a, b, lambda x: 0.56, lambda x: sheer_hb(x) - 0.28, sd)
            if p: parts.append((p, 7))
    # --- hatches
    _hatch(4.75, 0.50, 0.40, parts, steel)
    _hatch(2.55, 0.30, 0.26, parts, steel)
    # --- carbon line hoods outboard of the jacklines
    for sd in (1, -1):
        _hood(sd, 0.45, 6.0, 0.80, parts, steel)
    # --- woven webbing jacklines: wide flat straps 3-5 mm proud with a gentle wave between tie-downs, stitched edges, shackled padeyes at both ends and mid-span
    ties = (6.4, 4.0, 1.8, -0.9)
    for sd in (1, -1):
        xs_ = [x for x in np.arange(-0.9, 6.41, 0.1)]
        def wave(x):
            for t0, t1 in zip(ties[1:][::-1], ties[:-1][::-1]):
                if t0 <= x <= t1: return 0.004 * math.sin(math.pi * (x - t0) / (t1 - t0))
            return 0.0
        pts = [(x, sd * 0.62) for x in xs_]
        rings = []
        for i, p in enumerate(pts):
            x, y = p
            a = (x, y + 0.019, deck_z(x, y + 0.019) + 0.0075 + wave(x)); b = (x, y - 0.019, deck_z(x, y - 0.019) + 0.0075 + wave(x))
            rings.append([a, (x, y + 0.017, a[2] + 0.0035), (x, y - 0.017, b[2] + 0.0035), b])
        parts.append((_outward(loft(rings, cap_start="ngon", cap_end="ngon")), 3))
        for off in (0.013, -0.013):                                                                                                  # stitched edges
            parts.append((_ribbon(pts, 0.0022, 0.0115 + 0.001, off=off), 9))
        for xp in ties:
            _dring(xp, sd * 0.62, steel, parts, sd)
    # --- smooth braided ropes (round, 12 segments): halyard / furler tails from the mast organiser into the hoods' aft mouths and out of the forward mouths; a rust lashing line along the starboard jackline
    mx = X_MAST
    for sd, cols in ((1, (10, 11)), (-1, (10, 10))):
        for k, mat in enumerate(cols):
            o = 0.034 * k
            aft = _smooth([(mx + 0.80, sd * (0.10 + o)), (mx + 0.95, sd * (0.30 + o)), (0.15, sd * (0.64 + o)), (0.45, sd * (0.80 + o * 0.35))], 8)
            parts.append((_cable(aft, 0.009), mat))
            fwd = _smooth([(6.0, sd * (0.80 + o * 0.35)), (6.35, sd * (0.84 + o)), (6.75, sd * (0.98 + o * 0.6)), (7.0, sd * (1.02 + o * 0.6))], 8)
            parts.append((_cable(fwd, 0.009), mat))
        parts.append((_box(7.0, sd * 1.02, 0.06, 0.03, 0.03, dz=0.0), 0))
        steel.append((_box(7.0, sd * 1.02, 0.045, 0.008, 0.012, z0=deck_z(7.0, sd * 1.02) + 0.03), 1))
    lash = _smooth([(1.6, 0.675), (2.6, 0.66), (3.7, 0.69), (4.7, 0.65), (5.7, 0.68), (6.3, 0.66)], 12)
    parts.append((_cable(lash, 0.009, lifts=[(0.35 + 1.0 * k, 0.85 + 1.0 * k, 0.010) for k in range(4)]), 11))
    for xc in (2.2, 3.2, 4.2, 5.2):                                                                                                  # small clips holding the lashing to the jackline
        steel.append((tube((xc, 0.69, deck_z(xc, 0.69) + 0.020), (xc, 0.635, deck_z(xc, 0.635) + 0.018), 0.0042, n=6), 1))
    # --- fairlead covers on the outboard margin
    for sd in (1, -1):
        for xf in (5.6, 3.9, 2.2, 0.5):
            y = sd * edge_y(xf, 0.30)
            parts.append((_box(xf, y, 0.17, 0.045, 0.030, dz=-0.004), 0))
            steel.append((tube((xf + 0.17, y, deck_z(xf, y) + 0.018), (xf + 0.17, y, deck_z(xf, y) + 0.030), 0.028, n=14), 1))
    # --- toe-rail strip
    for sd in (1, -1):
        pts = [(x, sd * (sheer_hb(x) - 0.02)) for x in np.arange(-8.6, 8.3, 0.3)]
        parts.append((_ribbon(pts, 0.06, 0.012), 0))
    # --- lifeline net: very fine dark dyneema diamonds, turnbuckles at the line ends
    H = 0.55
    for sd in (1, -1):
        step = 0.14
        for x in np.arange(-8.6, 6.2, step):
            for (x0, x1) in ((x, x + step), (x + step, x)):
                a = (x0, sd * (sheer_hb(x0) - 0.07)); b = (x1, sd * (sheer_hb(x1) - 0.07))
                parts.append((tube((a[0], a[1], deck_z(*a) + 0.02), (b[0], b[1], deck_z(*b) + H * 0.5), 0.0016, n=3), 4))
        for xt in (-8.7, 6.2):
            for hz in (H, H * 0.5):
                y = sd * (sheer_hb(xt) - 0.07); z = deck_z(xt, y) + hz
                steel.append((tube((xt - 0.05, y, z), (xt + 0.05, y, z), 0.012, n=8), 1))
                steel.append((tube((xt + 0.05, y, z), (xt + 0.09, y, z), 0.005, n=6), 1))
    # --- mast collar assembly
    mz = deck_z(mx, 0)
    parts.append((loft([_ellipse_ring(mx, 0, 0.46, 0.34, mz - 0.01), _ellipse_ring(mx, 0, 0.46, 0.34, mz + 0.03),
                        _ellipse_ring(mx, 0, 0.40, 0.28, mz + 0.03)], cap_start=False, cap_end="ngon"), 0))
    parts.append((loft([_ellipse_ring(mx, 0, 0.38, 0.26, mz + 0.03), _ellipse_ring(mx, 0, 0.35, 0.24, mz + 0.16)], cap_start=False, cap_end=False), 0))
    for bx, by in ((0.52, 0.0), (0.46, 0.20), (0.46, -0.20), (0.20, 0.40), (0.20, -0.40), (-0.42, 0.24), (-0.42, -0.24)):
        x, y = mx + bx, by
        z = deck_z(x, y)
        steel.append((tube((x, y, z + 0.005), (x, y, z + 0.06), 0.032, n=12), 1))
        steel.append((tube((x - 0.045, y, z + 0.03), (x + 0.045, y, z + 0.03), 0.010, n=8), 1))
        parts.append((_box(x, y, 0.05, 0.035, 0.012, dz=0.0), 0))
    parts.append((_box(mx + 0.70, 0.0, 0.11, 0.24, 0.05, dz=0.0), 0))
    for k in range(4):
        steel.append((tube((mx + 0.70 + 0.07 - k * 0.045, -0.20, deck_z(mx + 0.7, 0) + 0.056), (mx + 0.70 + 0.07 - k * 0.045, 0.20, deck_z(mx + 0.7, 0) + 0.056), 0.012, n=8), 1))
    for sd in (1, -1):
        x0, y0 = mx + 0.62, sd * 0.11
        z0 = deck_z(x0, y0)
        steel.append((tube((x0, y0, z0 + 0.01), (x0 - 0.12, y0, z0 + 0.30), 0.045, 0.04, n=12), 1))
        steel.append((tube((x0 - 0.12, y0, z0 + 0.30), (mx + 0.12, y0, z0 + 0.60), 0.022, n=10), 1))
    # --- solar panels flanking the mast base: glossy dark-blue glass in a thin frame, crisp silver cell lines and bus bars
    zs = 0.011
    for sd in (1, -1):
        cx, cy, hl, hw = 0.85, sd * 1.15, 0.55, 0.22
        parts.append((loft([_ring(cx, cy, hl, hw, 0.0, zs - 0.004, 0.03), _ring(cx, cy, hl, hw, 0.0, zs + 0.007, 0.03), _ring(cx, cy, hl, hw, 0.014, zs + 0.007, 0.03), _ring(cx, cy, hl, hw, 0.016, zs + 0.0005, 0.03)],
                           cap_start=False, cap_end="ngon"), 0))                                                           # frame
        parts.append((loft([_ring(cx, cy, hl, hw, 0.016, zs - 0.002, 0.03), _ring(cx, cy, hl, hw, 0.016, zs + 0.0005, 0.03)],
                           cap_start=False, cap_end="ngon"), 9))                                                           # dark backing under the glass
        parts.append((loft([_ring(cx, cy, hl, hw, 0.016, zs + 0.0006, 0.03), _ring(cx, cy, hl, hw, 0.018, zs + 0.0035, 0.03)],
                           cap_start=False, cap_end="ngon"), 5))                                                           # glass
        for k in range(1, 12):
            xk = cx - hl + k * (2 * hl / 12)
            parts.append((_ribbon([(xk, cy - hw + 0.03), (xk, cy + hw - 0.03)], 0.0022, zs + 0.0045), 6))
        for k in range(1, 6):
            yk = cy - hw + k * (2 * hw / 6)
            parts.append((_ribbon([(cx - hl + 0.03, yk), (cx + hl - 0.03, yk)], 0.0035, zs + 0.0045), 6))

    # --- coachroof: wipers, antennas, radar dome, instrument pods, a flexible solar panel (positions from ray-casting the roof)
    bpy.context.view_layer.update()
    roof = bpy.data.objects.get("Coachroof")
    from mathutils import Vector
    def roof_pt(x, y):
        hit, loc, nrm, _ = roof.ray_cast(Vector((x, y, 6.0)), Vector((0, 0, -1)))
        return (np.array(loc), np.array(nrm)) if hit else (None, None)
    for sd in (1, -1):
        p, n = roof_pt(-2.05, sd * 0.42)
        if p is not None:
            q, _ = roof_pt(-2.05, sd * 0.05)
            if q is not None:
                steel.append((tube(p + n * 0.004, p + n * 0.03, 0.014, n=8), 1))
                steel.append((tube(p + n * 0.03, q + n * 0.012, 0.006, n=6), 1))
                parts.append((tube(p + n * 0.02 + np.array([0.06, 0, 0]), q + n * 0.02 + np.array([0.06, 0, 0]), 0.004, n=5), 0))
        a, na = roof_pt(-3.5, sd * 0.55)
        if a is not None:
            steel.append((tube(a, a + np.array([0, 0, 0.95]), 0.005, 0.0025, n=6), 1))
            steel.append((tube(a, a + np.array([0, 0, 0.06]), 0.012, n=8), 1))
        pp, npn = roof_pt(-2.85, sd * 0.35)
        if pp is not None:
            parts.append((_box(pp[0], pp[1], 0.07, 0.05, 0.05, z0=pp[2] - 0.01), 0))
            parts.append((_box(pp[0] - 0.012, pp[1], 0.004, 0.04, 0.035, z0=pp[2] + 0.025), 8))
    rp, rn = roof_pt(-3.1, 0.0)
    if rp is not None:
        steel.append((tube(rp, rp + np.array([0, 0, 0.05]), 0.05, n=14), 1))
        parts.append((tube(rp + np.array([0, 0, 0.05]), rp + np.array([0, 0, 0.17]), 0.17, 0.12, n=18), 0))
        parts.append((tube(rp + np.array([0, 0, 0.17]), rp + np.array([0, 0, 0.21]), 0.12, 0.05, n=18), 0))
    for sd in (1, -1):
        rings = []
        for x in np.linspace(-3.9, -3.15, 4):
            ring = []
            for y in np.linspace(0.30, 0.78, 5) * sd:
                p, n = roof_pt(x, y)
                if p is None: ring = None; break
                ring.append(tuple(p + n * 0.006))
            if ring is None: rings = None; break
            rings.append(ring)
        if rings:
            parts.append((loft(rings, close_ring=False, cap_start=False, cap_end=False), 5))
    v, f, uv, mi = merge(parts + steel)
    return new_obj("DeckDetail", v, f, uv, [mats["grip"], mats["steel"], mats["seam"], mats["webbing"], mats["net"], mats["solar"], mats["solargrid"],
                                           mats["grip2"], mats["bubble"], mats["gap"], mats["rope_grey"], mats["rope_red"]],
                   mi, parent=parent, sharp_deg=50)


# ---------------------------------------------------------------- main
def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = 'METRIC'
    mats = {
        "livery": material("Livery_Hull", (0.92, 0.93, 0.93), 0.12),
        "deck": material("Deck_Gloss", (0.86, 0.87, 0.88), 0.22),
        "cabin": material("IMOCA_CabinGelcoat", (0.79, 0.81, 0.83), 0.14),
        "rubber": material("IMOCA_RubberGasket", (0.008, 0.008, 0.009), 0.85),
        "grip": material("IMOCA_SatinGrey_Paint", (0.028, 0.031, 0.036), 0.62),         # the structural deck: dark satin carbon #1C1C20 (2x2 twill from BoatMaterialDetails)
        "grip2": material("IMOCA_NonSkidCoarse", (0.0185, 0.0195, 0.0235), 0.80),   # raised pads / hatch lids: dead-matte charcoal #2A2A2E
        "seam": material("Deck_Seam_Carbon", (0.010, 0.010, 0.012), 0.5),
        "gap": material("Seam_Gap_Black", (0.0015, 0.0015, 0.002), 0.7),
        "rope_grey": material("IMOCA_BraidedRope_Grey", (0.085, 0.088, 0.092), 0.85),
        "rope_red": material("IMOCA_BraidedRope_Rust", (0.15, 0.065, 0.035), 0.9),
        "rope_blue": material("IMOCA_BraidedRope_Spare", (0.085, 0.088, 0.092), 0.85),
        "webbing": material("IMOCA_Webbing", (0.42, 0.17, 0.02), 0.85),            # weathered ochre / amber
        "net": material("Net_Dyneema", (0.10, 0.10, 0.11), 0.9),
        "solar": material("IMOCA_SolarGlass", (0.003, 0.006, 0.018), 0.11),
        "solargrid": material("Solar_Cells", (0.30, 0.31, 0.34), 0.4, 0.7),
        "bubble": material("Window_Tint_Bubble", (0.01, 0.015, 0.02), 0.05),
        "antifoul": material("Hull_Antifouling", (0.05, 0.055, 0.07), 0.65),
        "shelter": material("Shelter_Interior", (0.10, 0.10, 0.11), 0.8),
        "winch": material("Winch_Matte", (0.03, 0.03, 0.03), 0.75),
        "hardware": material("Hardware_Carbon", (0.05, 0.05, 0.06), 0.4, 0.6),
        "hivis": material("Appendage_HiVis", (1.0, 0.0595, 0.0), 0.3),          # #FF4500 safety orange
        "foil": material("Foil_HiVis", (1.0, 0.0595, 0.0), 0.25),
        "navy": material("Livery_Navy", (0.0056, 0.0116, 0.0262), 0.15),         # #111C2D
        "window": material("Window_Tint", (0.012, 0.018, 0.03), 0.09, 0.0),
        "steel": material("IMOCA_StainlessMetal", (0.78, 0.79, 0.80), 0.22, 1.0),
    }
    os.makedirs(ROOT, exist_ok=True)
    png = os.path.join(ROOT, f"{SLUG}_livery.png")
    if not os.path.exists(png):          # Blender's bundled Python has no PIL: reuse a livery PNG made by the website pipeline (same hull UV layout)
        png = make_livery(png, 2 * (5 + 1 + 3 + NT + NB + 1) - 2)
    livery_material(mats["livery"], png)
    root = bpy.data.objects.new("IMOCA60", None)
    scn.collection.objects.link(root)
    build_hull(mats, root)
    build_coachroof(mats, root)
    build_deck_gear(mats, root)
    build_deck_detail(mats, root)
    build_keel(mats, root)
    build_rudder("Pivot_Rudder_Port", 1, mats, root)
    build_rudder("Pivot_Rudder_Stbd", -1, mats, root)
    build_foil("Pivot_Foil_Port", 1, mats, root)
    build_foil("Pivot_Foil_Stbd", -1, mats, root)
    build_foil_slots(mats, root)
    build_cockpit_gear(mats, root)
    mast = build_mast(mats, root)
    bpy.context.view_layer.update()
    build_rigging(mats, mast)

    import bmesh
    for ob in scn.objects:
        if ob.type == 'MESH':
            bm = bmesh.new(); bm.from_mesh(ob.data)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            bm.to_mesh(ob.data); bm.free()
    os.makedirs(ROOT, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, f"{SLUG}.blend"))
    bpy.ops.export_scene.gltf(filepath=os.path.join(ROOT, f"{SLUG}.glb"), export_format='GLB', export_apply=True, export_yup=True)
    # report extents
    from mathutils import Vector
    pts = [ob.matrix_world @ Vector(c) for ob in scn.objects if ob.type == 'MESH' for c in ob.bound_box]
    hull = bpy.data.objects["Hull"]
    hp = [hull.matrix_world @ v.co for v in hull.data.vertices]
    print("hull x %.2f..%.2f  y +-%.2f  z %.2f..%.2f" % (min(p.x for p in hp), max(p.x for p in hp),
          max(p.y for p in hp), min(p.z for p in hp), max(p.z for p in hp)))
    print("all  x %.2f..%.2f  y +-%.2f  z %.2f..%.2f" % (min(p.x for p in pts), max(p.x for p in pts),
          max(p.y for p in pts), min(p.z for p in pts), max(p.z for p in pts)))
    print("built", SLUG)


main()
