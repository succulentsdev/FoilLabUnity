"""Builds the west-waterfront CDA structures (NIC campus, Fort Grounds, Spokane River docks, NIC beach props) in Blender, saves the master .blend and
exports Assets/StreamingAssets/landmarks/cda-waterfront/cda-west-*.glb (+ sibling .json footprint files).

  python extract_osm.py ; blender -b <astra blend> --python sample_terrain.py ; python prep_buildings.py ; python make_textures.py   (data steps, done once)
  D:/Blender/blender.exe -b --python build_west.py -- [groupname ...]

Frame: pipeline-local metres (== Astra's blend). Export bakes the same E,N,z -> Unity world matrix as Tools/VenueBake/blender_cda_astra.py."""
import bpy, bmesh, json, math, os, sys, random
import numpy as np
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import importlib, kit, building
importlib.reload(kit); importlib.reload(building)
from kit import *
from building import *
from common import AFF, web, local_from_web

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "StreamingAssets", "landmarks", "cda-waterfront")
ASTRA = json.load(open(os.path.join(ROOT, "Assets", "StreamingAssets", "landmarks", "cda-astra", "cda-astra.json")))
S = 0.7
a, b, c, d, tx, tz = (AFF[k] for k in ("a", "b", "c", "d", "tx", "tz"))
TO_UNITY = Matrix(((-a, -b, 0, -tx), (c, d, 0, tz), (0, 0, S, 0), (0, 0, 0, 1)))
only = [x for x in sys.argv[sys.argv.index("--") + 1:]] if "--" in sys.argv else []

T = np.load(os.path.join(HERE, "data", "terrain_west.npz")); H = T["H"]; E0 = float(T["E0"]); N0 = float(T["N0"]); ST = float(T["step"])


def ground(e, n):
    i = min(max(int(round((e - E0) / ST)), 0), H.shape[1] - 1); j = min(max(int(round((n - N0) / ST)), 0), H.shape[0] - 1)
    v = float(H[j, i]); return 0.5 if v != v else v


def inpoly(p, poly):
    x, y = p; ins = False; n = len(poly)
    for i in range(n):
        x1, y1 = poly[i]; x2, y2 = poly[(i + 1) % n]
        if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1 + 1e-12) + x1: ins = not ins
    return ins


# Astra's hulls in the web frame -> a list of (bbox, poly, kind, name) to avoid duplicating her work
AH = []
for h in ASTRA["hulls"]:
    pp = [(h["hull"][i], h["hull"][i + 1]) for i in range(0, len(h["hull"]), 2)]
    AH.append((min(p[0] for p in pp), max(p[0] for p in pp), min(p[1] for p in pp), max(p[1] for p in pp), pp, h["kind"], h["name"]))
REPLACE_ASTRA = {"CDA_Link_nic-seiter64-upper-roofs", "CDA_Link_nic-siebert74-roof-mass"}   # we rebuild these two buildings whole


def astra_covers(wp, margin=0.0):
    for x0, x1, z0, z1, pp, kind, name in AH:
        if kind == "tree" or name in REPLACE_ASTRA: continue
        if wp[0] < x0 - margin or wp[0] > x1 + margin or wp[1] < z0 - margin or wp[1] > z1 + margin: continue
        if inpoly(wp, pp): return True
    return False


scene = bpy.context.scene
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
for cname in [c.name for c in bpy.data.collections]: bpy.data.collections.remove(bpy.data.collections[cname])
GROUPS = {}   # name -> dict(coll, acc, hulls)


def group(name):
    if name not in GROUPS:
        coll = bpy.data.collections.new("WEST_" + name); scene.collection.children.link(coll)
        GROUPS[name] = dict(coll=coll, acc=Acc("cda-west-" + name), hulls=[])
    return GROUPS[name]


def add_hull(g, name, kind, poly, z0, z1):
    wp = [web(*p) for p in poly]
    g["hulls"].append(dict(name=name, kind=kind, hull=[round(v, 2) for p in wp for v in p], z0=round(z0, 1), z1=round(z1, 1)))


# ---- buildings ---------------------------------------------------------------------------------------------------------------------
BL = json.load(open(os.path.join(HERE, "buildings_west.json")))
# real roofs (roof_survey.py: 1 m lidar DSM - ground for heights, the 0.49 m ortho for roof colour), keyed by OSM id
SURV = json.load(open(os.path.join(HERE, "data", "roofs.json"))) if os.path.exists(os.path.join(HERE, "data", "roofs.json")) else {}


def roof_from_rgb(rgb):
    """Ortho roof colour (hazy, blue-biased) -> the nearest roof texture."""
    r, gg, b = rgb; lum = (r + gg + b) / 3
    if lum > 0.72: return "metal_grey"
    if lum < 0.30: return "shingle_black" if lum < 0.22 else "shingle_charcoal"
    if r - b > 0.06 and r - gg > 0.03: return "shingle_red" if r > 0.55 and r - gg > 0.12 else "shingle_brown"
    if gg - r > 0.03 and gg >= b - 0.02: return "shingle_green" if lum < 0.42 else "metal_green"
    if b - r > 0.2: return "metal_blue"
    return "shingle_weathered" if lum > 0.5 else "shingle_grey"


def fit_height(spec, sv):
    """Floors x floor height so the wall top lands on the lidar: flat roofs on the roof median (parapet top), pitched on the eave."""
    if not sv: return spec
    flat = spec["roof"] == "flat"
    h = min(max(sv["mid"] if flat else sv["eave"], 3.2), 22.0)
    target = h - (0.75 if flat else 0.25)
    fl = spec.get("floors", 2)
    if not 2.8 <= target / fl <= 5.6: fl = max(1, int(round(target / 4.0)))
    spec["floors"] = fl; spec["fh"] = round(target / fl, 2); spec.pop("extra", None)
    return spec


def surveyed_spec(nm, sv):
    s = dict(CAMPUS[nm])
    if sv:
        lum = sum(sv["roof_rgb"]) / 3
        if lum > 0.78 and nm != "Paul Bunyan Restaurant":   # NIC's white membrane roofs
            s.update(roof="flat", roof_mat="gravel_membrane"); s.pop("pitch", None)
        elif s["roof"] != "flat" and "roof_mat" in s:
            s["roof_mat"] = roof_from_rgb(sv["roof_rgb"])
        s = fit_height(s, sv)
    return s
n_b = 0; skipped = 0
for bd in BL:
    tags = bd["tags"]; nm = tags.get("name", "")
    wc = bd["c"]
    if 685 < wc[0] < 1650 or wc[0] > 2450: continue
    if bd["g1"] != bd["g1"]: continue
    forced = nm in ("Seiter Hall", "Siebert Building")
    if not forced and astra_covers(tuple(wc), 1.0): skipped += 1; continue
    poly = clean(bd["pts"])
    if len(poly) < 3 or abs(area2(poly)) < 9: continue
    gname = "sanders" if wc[0] > 1650 else ("nic" if 100 <= wc[0] < 460 else ("fort-grounds" if wc[0] >= 460 else "river"))
    if only and gname not in only: continue
    g = group(gname)
    rng = random.Random(bd["id"])
    gs = [ground(*p) for p in poly] + [ground(*((p[0] + q[0]) / 2, (p[1] + q[1]) / 2)) for p, q in zip(poly, poly[1:] + poly[:1])]
    g0 = min(gs); g1 = sum(gs) / len(gs)
    area = abs(area2(poly))
    sv = SURV.get(str(bd["id"]))
    if nm in CAMPUS: top = civic(g["acc"], poly, g0, g1, surveyed_spec(nm, sv), rng)
    elif sv and sum(sv["roof_rgb"]) / 3 > 0.76 and area > 250:   # big near-white roof in the ortho: flat membrane commercial / institutional block
        top = civic(g["acc"], poly, g0, g1, fit_height(dict(floors=1, fh=4.2, wall=rng.choice(("stucco_cream", "stucco_tan", "stucco_grey", "siding_grey")), roof="flat", roof_mat="gravel_membrane", win="ribbon"), sv), rng)
    elif area > 700 and tags.get("building") in ("yes", "commercial", "retail", "industrial") and not tags.get("name"):
        top = civic(g["acc"], poly, g0, g1, dict(floors=2 if area < 1500 else 1, fh=4.2, wall=rng.choice(("stucco_cream", "stucco_tan", "stucco_grey", "siding_grey")), roof="flat", win="ribbon"), rng)
    else:
        ht = dict(tags)
        if sv: ht["_eave"] = sv["eave"]; ht["_roof"] = roof_from_rgb(sv["roof_rgb"])
        top = house(g["acc"], poly, g0, g1, rng, ht, area)
    add_hull(g, nm or "west-%d" % bd["id"], "building", poly, g0, top); n_b += 1
print("WEST buildings", n_b, "skipped (Astra covers)", skipped)

# ---- Fort Sherman chapel (not in the OSM extract): a small white clapboard church with a steeple on the NIC parade-ground side -------------------------
if not only or "nic" in only:
    g = group("nic"); acc = g["acc"]
    wp = (338.0, -392.0)   # placeholder spot checked against footprints below
    cxy = local_from_web(*wp)
    ok = True
    for bd in BL:
        for p in bd["pts"]:
            if math.hypot(p[0] - cxy[0], p[1] - cxy[1]) < 14: ok = False
    if ok:
        gz = ground(*cxy); zf = gz + 0.3; ang = math.atan2(local_from_web(wp[0] + 1, wp[1])[1] - cxy[1], local_from_web(wp[0] + 1, wp[1])[0] - cxy[0])
        sid = tex_for("siding_white"); rf = tex_for("shingle_grey")
        nav = (6.6, 13.0); ca, sa = math.cos(ang), math.sin(ang)
        def rot(x, y): return (cxy[0] + ca * x - sa * y, cxy[1] + sa * x + ca * y)
        P = [rot(-nav[0] / 2, -nav[1] / 2), rot(nav[0] / 2, -nav[1] / 2), rot(nav[0] / 2, nav[1] / 2), rot(-nav[0] / 2, nav[1] / 2)]
        poly = clean(P); walls(acc, poly, gz - 0.4, zf, zf + 4.6, sid, tex_for("concrete_light"), 1.0)
        windows(acc, poly, zf, 1, 4.6, "house", random.Random(5))
        roof_pitched(acc, poly, zf + 4.6, "gable", 38, 0.4, rf, sid, random.Random(5), chimney=False)
        T0 = rot(0, -nav[1] / 2 - 1.4)
        tw = 3.0
        tp = clean([rot(-tw / 2, -nav[1] / 2 - 2.9), rot(tw / 2, -nav[1] / 2 - 2.9), rot(tw / 2, -nav[1] / 2 + 0.1), rot(-tw / 2, -nav[1] / 2 + 0.1)])
        walls(acc, tp, gz - 0.4, zf, zf + 9.0, sid, tex_for("concrete_light"), 1.0)
        # belfry + steeple
        sx, sy = T0
        for i in range(4):
            A = tp[i]; B = tp[(i + 1) % 4]
            acc.tri((A[0], A[1], zf + 9.0), (B[0], B[1], zf + 9.0), (sx, sy, zf + 16.5), rf[0], [(0, 0), (3 / 2, 0), (0.75, 3)])
        acc.cyl(sx, sy, 0.12, zf + 16.5, zf + 18.2, metal_dark(), 4)
        add_hull(g, "cda-west fort sherman chapel", "building", poly, gz, zf + 18)

# ---- docks along the Spokane River / Blackwell (OSM piers not already covered by Astra's marina set) ----------------------------------------------------
OSM = json.load(open(os.path.join(HERE, "osm_west.json")))
if not only or "river-docks" in only:
    g = group("river-docks"); acc = g["acc"]
    deck = tex_for("deck_weathered"); dd = tex_for("deck_grey")
    nd = 0
    for e in OSM:
        if e["tags"].get("man_made") != "pier": continue
        pts = e["pts"]
        if any(astra_covers(web(*p), 2.0) for p in pts): continue
        if e["c"][0] > 100: continue
        closed = pts[0] == pts[-1]
        zt = 0.55; wd = 2.0
        rng = random.Random(e["id"])
        hullpts = []
        if closed and len(pts) > 3:
            pp = clean(pts); acc.poly_flat(pp, zt, deck[0], 1.0)
            n = len(pp)
            for i in range(n):
                A, B = pp[i], pp[(i + 1) % n]; acc.wallquad(A, B, zt - 0.2, zt, dd[0], 1.0)
                for k in range(max(1, int(math.hypot(B[0] - A[0], B[1] - A[1]) / 3.0))):
                    acc.cyl(A[0] + (B[0] - A[0]) * (k + 0.5) / max(1, int(math.hypot(B[0] - A[0], B[1] - A[1]) / 3.0)), A[1] + (B[1] - A[1]) * (k + 0.5) / max(1, int(math.hypot(B[0] - A[0], B[1] - A[1]) / 3.0)), 0.13, -2.5, zt + 0.5, pile())
            hullpts = pp
        else:
            for p0, p1 in zip(pts[:-1], pts[1:]):
                L = math.hypot(p1[0] - p0[0], p1[1] - p0[1])
                if L < 1.0: continue
                dx, dy = (p1[0] - p0[0]) / L, (p1[1] - p0[1]) / L; nx, ny = -dy, dx
                P = [(p0[0] + nx * wd / 2, p0[1] + ny * wd / 2), (p1[0] + nx * wd / 2, p1[1] + ny * wd / 2), (p1[0] - nx * wd / 2, p1[1] - ny * wd / 2), (p0[0] - nx * wd / 2, p0[1] - ny * wd / 2)]
                acc.quad((P[0][0], P[0][1], zt), (P[3][0], P[3][1], zt), (P[2][0], P[2][1], zt), (P[1][0], P[1][1], zt), deck[0], [(0, 0), (wd, 0), (wd, L), (0, L)])
                acc.quad((P[0][0], P[0][1], zt - 0.22), (P[1][0], P[1][1], zt - 0.22), (P[1][0], P[1][1], zt), (P[0][0], P[0][1], zt), dd[0])
                acc.quad((P[3][0], P[3][1], zt), (P[2][0], P[2][1], zt), (P[2][0], P[2][1], zt - 0.22), (P[3][0], P[3][1], zt - 0.22), dd[0])
                acc.quad((P[1][0], P[1][1], zt - 0.22), (P[2][0], P[2][1], zt - 0.22), (P[2][0], P[2][1], zt), (P[1][0], P[1][1], zt), dd[0])
                acc.quad((P[3][0], P[3][1], zt), (P[0][0], P[0][1], zt), (P[0][0], P[0][1], zt - 0.22), (P[3][0], P[3][1], zt - 0.22), dd[0])
                k = 0
                for t in np.arange(0.0, L + 0.01, 3.5):
                    for s in (-1, 1):
                        acc.cyl(p0[0] + dx * t + nx * s * (wd / 2 + 0.05), p0[1] + dy * t + ny * s * (wd / 2 + 0.05), 0.13, -2.5, zt + (0.9 if k % 2 == 0 else 0.35), pile(), 6)
                    k += 1
                hullpts += [(P[0][0], P[0][1]), (P[1][0], P[1][1])]
            if len(hullpts) >= 4:
                hp = [hullpts[i] for i in range(0, len(hullpts), 2)] + [hullpts[i] for i in range(len(hullpts) - 1, 0, -2)]
                hullpts = clean(hp)
        if len(hullpts) >= 3: add_hull(g, "west-dock-%d" % e["id"], "dock", hullpts, 0, 1.5); nd += 1
    # The Cedars floating restaurant (river mouth, ortho 2026): round cedar dining room under a radial shake cone, a dark-roofed square wing, a
    # pale-roofed float house, two finger docks and a long teal covered gangway to the Blackwell shore. Floats at lake level.
    ced = (-1106.2, 259.5); ang = math.radians(61); cedw = tex_for("siding_brown"); dk = tex_for("deck_grey")
    acc.cyl(ced[0], ced[1], 11.0, -0.4, 0.75, dk[0], 24)                                   # float deck ring
    acc.cyl(ced[0], ced[1], 9.5, 0.75, 1.8, cedw[0], 24, cap=False)
    acc.cyl(ced[0], ced[1], 9.52, 1.8, 3.9, glass(), 24, cap=False)                        # window band all round
    acc.cyl(ced[0], ced[1], 9.5, 3.9, 5.0, cedw[0], 24, cap=False)
    roofm = mat_flat("cedars_shake", (112, 100, 86), 0.9); n = 24; R = 10.4
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        acc.tri((ced[0] + R * math.cos(a0), ced[1] + R * math.sin(a0), 4.8), (ced[0] + R * math.cos(a1), ced[1] + R * math.sin(a1), 4.8), (ced[0], ced[1], 9.2), roofm)
    acc.cyl(ced[0], ced[1], 0.6, 9.0, 10.0, trim_dark(), 8)                                 # cupola stub
    acc.box(-1098.3, 268.3, 13, 12, -0.4, 4.6, ang, cedw[0], mat_flat("cedars_wing_roof", (58, 56, 54), 0.8))
    acc.box(-1087.3, 265.3, 12, 13, -0.4, 4.0, ang, tex_for("siding_white")[0], mat_flat("cedars_float_roof", (196, 198, 194), 0.6))
    for a, b in (((-1096.2, 277.8), (-1078.7, 310.3)), ((-1074.5, 267.0), (-1055.7, 304.0)), ((-1083.0, 266.0), (-1074.5, 267.0))):
        L = math.dist(a, b); c = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2); acc.box(c[0], c[1], L, 3.0, -0.3, 0.55, math.atan2(b[1] - a[1], b[0] - a[0]), dk[0])
        nx_, ny_ = -(b[1] - a[1]) / L * 1.5, (b[0] - a[0]) / L * 1.5
        add_hull(g, "the-cedars-dock", "dock", [(a[0] + nx_, a[1] + ny_), (b[0] + nx_, b[1] + ny_), (b[0] - nx_, b[1] - ny_), (a[0] - nx_, a[1] - ny_)], 0, 1.0)
    ga, gb = (-1151.2, 311.2), (-1108.7, 271.2); zs = max(ground(*ga), 0.9) + 0.1; L = math.dist(ga, gb); ux, uy = (gb[0] - ga[0]) / L, (gb[1] - ga[1]) / L
    teal = mat_flat("cedars_gangway_teal", (40, 104, 100), 0.6)
    for k in range(int(L // 3)):                                                            # stepped deck down to the float + posts + teal canopy
        t0, t1 = k * 3.0, min((k + 1) * 3.0, L); z = zs + (0.9 - zs) * (t0 / L); c = (ga[0] + ux * (t0 + t1) / 2, ga[1] + uy * (t0 + t1) / 2)
        acc.box(c[0], c[1], t1 - t0, 3.0, z - 0.25, z, math.atan2(uy, ux), dk[0])
        acc.box(c[0], c[1], t1 - t0 + 0.05, 3.6, z + 2.6, z + 2.75, math.atan2(uy, ux), teal)
        for sd in (-1.6, 1.6): acc.cyl(c[0] - uy * sd, c[1] + ux * sd, 0.08, z, z + 2.6, teal, 6)
    add_hull(g, "The Cedars Floating Restaurant", "building", [(ced[0] + 11 * math.cos(2 * math.pi * i / 12), ced[1] + 11 * math.sin(2 * math.pi * i / 12)) for i in range(12)], -0.4, 10.0)
    print("WEST docks", nd)

# ---- NIC beach props -----------------------------------------------------------------------------------------------------------------------
def shore_wz(wx, wz0=-250, wz1=-180):
    """Web z where the ground drops below +0.9 m (the sand edge) scanning toward the lake."""
    for wz in np.arange(wz0, wz1, 0.5):
        if ground(*local_from_web(wx, wz)) < 0.9: return float(wz)
    return None


if not only or "nic-beach" in only:
    g = group("nic-beach"); acc = g["acc"]
    wood = tex_for("deck_cedar"); wd2 = tex_for("deck_weathered"); post = pile()
    rngb = random.Random(11)
    def place(wx, off):   # point `off` web-metres inland of the sand edge at web x
        sz = shore_wz(wx)
        if sz is None: return None
        p = local_from_web(wx, sz - off); return p[0], p[1], ground(*p)
    def facing_lake(wx):   # unit local vector toward the lake at the sand edge (web +z direction)
        p0 = local_from_web(wx, 0); p1 = local_from_web(wx, 1); l = math.hypot(p1[0] - p0[0], p1[1] - p0[1]); return ((p1[0] - p0[0]) / l, (p1[1] - p0[1]) / l)
    # volleyball courts: two nets + posts
    for wx, off in ((302, 7), (316, 7), (205, 8)):   # clear of the dock (wx 236) and the beached-cat row east of it
        r = place(wx, off)
        if not r: continue
        e, n, z = r; fx, fy = facing_lake(wx); ang = math.atan2(fx, -fy) if False else math.atan2(-fy, fx) + math.pi / 2 * 0
        ang = math.atan2(fy, fx) + math.pi / 2
        ux, uy = math.cos(ang), math.sin(ang)
        for s in (-4.3, 4.3): acc.cyl(e + ux * s, n + uy * s, 0.045, z, z + 2.45, metal_dark(), 6)
        acc.quad((e - ux * 4.3, n - uy * 4.3, z + 2.43), (e + ux * 4.3, n + uy * 4.3, z + 2.43), (e + ux * 4.3, n + uy * 4.3, z + 1.45), (e - ux * 4.3, n - uy * 4.3, z + 1.45), mat_flat("net", (28, 28, 30), 0.9),
                 [(0, 0), (9, 0), (9, 1), (0, 1)])
        acc.quad((e + ux * 4.3 + fx * 0.01, n + uy * 4.3 + fy * 0.01, z + 2.43), (e - ux * 4.3 + fx * 0.01, n - uy * 4.3 + fy * 0.01, z + 2.43), (e - ux * 4.3 + fx * 0.01, n - uy * 4.3 + fy * 0.01, z + 1.45), (e + ux * 4.3 + fx * 0.01, n + uy * 4.3 + fy * 0.01, z + 1.45), mat_flat("net", (28, 28, 30), 0.9), [(0, 0), (9, 0), (9, 1), (0, 1)])
        acc.quad((e - ux * 4.3, n - uy * 4.3, z + 2.45), (e + ux * 4.3, n + uy * 4.3, z + 2.45), (e + ux * 4.3, n + uy * 4.3, z + 2.38), (e - ux * 4.3, n - uy * 4.3, z + 2.38), trim())
    # lifeguard tower
    r = place(196, 12)   # west of the dock, not on its landing
    if r:
        e, n, z = r; fx, fy = facing_lake(236); ang = math.atan2(fy, fx)
        wm = mat_flat("lifeguard_red", (178, 44, 36), 0.6); wt = trim()
        for sx in (-0.7, 0.7):
            for sy in (-0.7, 0.7):
                px = e + math.cos(ang) * sx - math.sin(ang) * sy; py = n + math.sin(ang) * sx + math.cos(ang) * sy
                acc.box(px, py, 0.12, 0.12, z - 0.3, z + 2.3, 0, wt, wt)
        acc.box(e, n, 1.9, 1.9, z + 2.3, z + 2.45, ang, wd2[0], wd2[0])
        acc.box(e, n, 1.5, 1.5, z + 2.45, z + 3.4, ang, wm, wm)
        acc.box(e + math.cos(ang) * 0.76, n + math.sin(ang) * 0.76, 0.04, 1.2, z + 2.8, z + 3.2, ang, glass(), glass())
        acc.box(e, n, 2.6, 2.6, z + 3.4, z + 3.55, ang, wt, wt)
        for i in range(3): acc.box(e - math.sin(ang) * -1.1, n + math.cos(ang) * -1.1, 0.6, 0.06, z + 0.4 + i * 0.7, z + 0.46 + i * 0.7, ang, wt, wt)
        add_hull(g, "nic-lifeguard-stand", "ground", [(e - 1.3, n - 1.3), (e + 1.3, n - 1.3), (e + 1.3, n + 1.3), (e - 1.3, n + 1.3)], z, z + 3.6)
    # NIC sailing centre: a row of beached Hobie-style catamarans east of the dock, bows to the lake (photo reference: rows of cats on the sand)
    hullc = [(236, 236, 232), (236, 236, 232), (40, 90, 170), (236, 236, 232), (200, 40, 40)]
    sailc = [(240, 240, 236), (230, 70, 40), (40, 110, 200), (250, 200, 40), (240, 240, 236)]
    tramp = mat_flat("cat_tramp", (32, 36, 44), 0.8)
    for i, wx in enumerate(np.arange(246.0, 286.0, 3.4)):
        r = place(wx, 6.5 + (i % 2) * 0.6)
        if not r: continue
        e, n, z = r; fx, fy = facing_lake(wx); ang = math.atan2(fy, fx)   # box x axis = toward the lake
        hm = mat_flat("cat_hull%d" % (i % 5), hullc[i % 5], 0.35); sm = mat_flat("cat_sail%d" % (i % 5), sailc[i % 5], 0.7)
        px, py = -math.sin(ang), math.cos(ang)
        for s2 in (-1.15, 1.15):
            cx, cy = e + px * s2, n + py * s2
            acc.box(cx, cy, 5.0, 0.42, z + 0.02, z + 0.62, ang, hm, hm)
            acc.box(cx + fx * 2.7, cy + fy * 2.7, 0.5, 0.2, z + 0.2, z + 0.62, ang, hm, hm)   # bow taper
        acc.quad((e + px * 1.0 - fx * 1.6, n + py * 1.0 - fy * 1.6, z + 0.66), (e - px * 1.0 - fx * 1.6, n - py * 1.0 - fy * 1.6, z + 0.66),
                 (e - px * 1.0 + fx * 0.9, n - py * 1.0 + fy * 0.9, z + 0.66), (e + px * 1.0 + fx * 0.9, n + py * 1.0 + fy * 0.9, z + 0.66), tramp)
        acc.box(e + fx * 0.9, n + fy * 0.9, 0.08, 2.5, z + 0.6, z + 0.7, ang, metal_dark(), metal_dark())      # front beam
        acc.cyl(e + fx * 0.9, n + fy * 0.9, 0.05, z + 0.7, z + 8.8, mat_flat("cat_mast", (200, 202, 206), 0.3, 0.8), 6)
        acc.cyl(e + fx * 0.75, n + fy * 0.75, 0.13, z + 1.6, z + 8.0, sm, 6)   # furled main on the mast
    add_hull(g, "nic-beached-cats", "ground", [local_from_web(244, (shore_wz(244) or -200) - 10), local_from_web(288, (shore_wz(288) or -200) - 10),
                                               local_from_web(288, (shore_wz(288) or -200) - 2), local_from_web(244, (shore_wz(244) or -200) - 2)], 0, 9)
    # picnic tables, benches, bike racks, kayak racks, trash cans, light posts along the lawn edge
    for k, wx in enumerate(range(160, 330, 17)):
        r = place(wx + rngb.uniform(-3, 3), rngb.uniform(15, 22))
        if not r: continue
        e, n, z = r; fx, fy = facing_lake(wx); ang = math.atan2(fy, fx) + math.pi / 2
        kind = k % 4
        if kind == 0:   # picnic table
            acc.box(e, n, 1.8, 0.75, z + 0.72, z + 0.78, ang, wood[0], wood[0]); acc.box(e - fx * 0.7, n - fy * 0.7, 1.8, 0.28, z + 0.42, z + 0.46, ang, wood[0], wood[0]); acc.box(e + fx * 0.7, n + fy * 0.7, 1.8, 0.28, z + 0.42, z + 0.46, ang, wood[0], wood[0])
            for s in (-0.7, 0.7): acc.box(e + math.cos(ang) * s, n + math.sin(ang) * s, 0.08, 1.7, z, z + 0.72, ang, wood[0], wood[0])
        elif kind == 1:  # bench
            acc.box(e, n, 1.8, 0.45, z + 0.43, z + 0.48, ang, wood[0], wood[0]); acc.box(e - fx * 0.2, n - fy * 0.2, 1.8, 0.05, z + 0.6, z + 1.0, ang, wood[0], wood[0])
            for s in (-0.8, 0.8): acc.box(e + math.cos(ang) * s, n + math.sin(ang) * s, 0.06, 0.4, z, z + 0.43, ang, metal_dark(), metal_dark())
        elif kind == 2:  # light post
            acc.cyl(e, n, 0.07, z, z + 4.2, metal_dark(), 6); acc.box(e, n, 0.5, 0.3, z + 4.2, z + 4.35, ang, trim_dark(), trim_dark())
        else:   # kayak rack with three boats
            acc.box(e, n, 3.0, 0.15, z, z + 1.8, ang, wood[0], wood[0])
            for i, col in enumerate(((220, 120, 30), (40, 120, 200), (200, 50, 50))):
                acc.box(e - fx * 0.4, n - fy * 0.4, 0.55, 4.0, z + 0.25 + i * 0.55, z + 0.62 + i * 0.55, ang + math.pi / 2, mat_flat("kayak%d" % i, col, 0.45), None)
    # swimming-area buoys: 6 orange floats 28 m off the sand, in a line
    ob = mat_flat("buoy_orange", (240, 110, 20), 0.4); wb = mat_flat("buoy_white", (240, 240, 236), 0.4)
    for i in range(9):
        wx = 175 + i * 14; sz = shore_wz(wx)
        if sz is None: continue
        p = local_from_web(wx, sz + 34)
        acc.cyl(p[0], p[1], 0.22, -0.15, 0.3, ob if i % 2 == 0 else wb, 8)
        acc.cyl(p[0], p[1], 0.03, 0.3, 0.85, metal_dark(), 4)

# ---- Spokane River riverfront: Education Corridor seawall + promenade, Cheamkwet Park furniture, the wastewater plant, other bank buildings ---------
# (riverfront_prep.py: OSM 2026-12-18 + 1 m lidar; ground heights come from that data, terrain_west.npz stops at N 983)
RFP = os.path.join(HERE, "data", "riverfront.json")
if os.path.exists(RFP) and (not only or "riverfront" in only):
    RF = json.load(open(RFP)); g = group("riverfront"); acc = g["acc"]
    conc = tex_for("concrete_dark"); rip = tex_for("gravel_dark"); capm = tex_for("concrete_light")[0]; rail = metal_dark()
    # seawall (photos: J-U-B Education Corridor, Grant's shot from Blackwell): a straight rust-brown steel sheet-pile wall with a pale concrete cap that
    # stands ~1 m above the asphalt trail as the parapet (no railing, no lamps on it); the overlook bastion is pale concrete. 3 m riverward of the
    # steepest bank drop so the smoothed DEM bank stays behind it; riprap toe at its foot.
    pilem = tex_for("metal_sheetpile"); bastm = tex_for("concrete_light"); asph = mat_flat("trail_asphalt", (70, 70, 72), 0.85)
    nwall = 0
    for run in RF["seawall"]:
        W = [(w[0] + w[3] * 3.0, w[1] + w[4] * 3.0, w[2], w[3], w[4], w[5] if len(w) > 5 else 0) for w in run]
        u0 = 0.0
        for a, b in zip(W[:-1], W[1:]):
            A, B = (a[0], a[1]), (b[0], b[1]); top = (a[2] + b[2]) / 2; seg = math.dist(A, B)
            if seg < 0.3: continue
            fm = bastm if (a[5] or b[5]) else pilem; ztop = top + 1.0
            acc.wallquad(B, A, -1.4, ztop, fm[0], fm[1], u0); acc.wallquad(A, B, -1.4, ztop, fm[0], fm[1], u0); u0 += seg   # river face + trail-side parapet face
            Ai = (a[0] - a[3] * 0.45, a[1] - a[4] * 0.45); Bi = (b[0] - b[3] * 0.45, b[1] - b[4] * 0.45)
            Ao = (a[0] + a[3] * 0.08, a[1] + a[4] * 0.08); Bo = (b[0] + b[3] * 0.08, b[1] + b[4] * 0.08)
            acc.quad((Ao[0], Ao[1], ztop + 0.18), (Bo[0], Bo[1], ztop + 0.18), (Bi[0], Bi[1], ztop + 0.18), (Ai[0], Ai[1], ztop + 0.18), capm)   # cap
            acc.wallquad(Bo, Ao, ztop, ztop + 0.18, capm); acc.wallquad(Ai, Bi, ztop, ztop + 0.18, capm)
            Ta = (a[0] + a[3] * 3.2, a[1] + a[4] * 3.2); Tb = (b[0] + b[3] * 3.2, b[1] + b[4] * 3.2)   # riprap toe: wall foot (+1.0) down to -0.9, 3.2 m out
            acc.quad((A[0], A[1], 1.0), (Ta[0], Ta[1], -0.9), (Tb[0], Tb[1], -0.9), (B[0], B[1], 1.0), rip[0]); acc.quad((B[0], B[1], 1.0), (Tb[0], Tb[1], -0.9), (Ta[0], Ta[1], -0.9), (A[0], A[1], 1.0), rip[0])
            Ap = (a[0] - a[3] * 4.5, a[1] - a[4] * 4.5); Bp = (b[0] - b[3] * 4.5, b[1] - b[4] * 4.5)
            acc.quad((Ai[0], Ai[1], top + 0.05), (Bi[0], Bi[1], top + 0.05), (Bp[0], Bp[1], top + 0.05), (Ap[0], Ap[1], top + 0.05), asph)  # trail
        hp = [(w[0] + w[3] * 3.2, w[1] + w[4] * 3.2) for w in W] + [(w[0] - w[3] * 4.6, w[1] - w[4] * 4.6) for w in W[::-1]]
        add_hull(g, "riverfront-seawall-%d" % nwall, "ground", clean(hp[::3] if len(hp) > 60 else hp), -1.4, max(w[2] for w in W) + 1.2); nwall += 1

    # clarifiers: concrete ring wall, dark water, centre drive column and the rotating bridge
    wat = mat_flat("clarifier_water", (46, 62, 56), 0.15); cm = tex_for("concrete_light")
    for c in RF["clarifiers"]:
        P = np.array(c["pts"]); cx, cy = P.mean(0); r = float(np.mean(np.hypot(P[:, 0] - cx, P[:, 1] - cy))); z = c["g"]
        acc.cyl(cx, cy, r, z - 0.5, z + 1.1, cm[0], 32)
        acc.cyl(cx, cy, r - 0.35, z + 0.75, z + 0.8, wat, 32)
        acc.cyl(cx, cy, 1.2, z + 0.8, z + 2.6, cm[0], 12)
        acc.box(cx + r / 2, cy, r, 1.4, z + 1.5, z + 1.9, 0.6, rail, rail)
        for s2 in (-0.7, 0.7): acc.box(cx + r / 2 - math.sin(0.6) * s2, cy + math.cos(0.6) * s2, r, 0.04, z + 2.6, z + 2.64, 0.6, rail, rail)
        add_hull(g, "riverfront-clarifier-%d" % c["id"], "building", [(cx + r * math.cos(t), cy + r * math.sin(t)) for t in np.linspace(0, 2 * math.pi, 12, endpoint=False)], z, z + 2.6)

    # buildings: round ones are plant tanks (digesters get a white dome); the rest via the campus / house generators with the lidar + ortho survey
    def dome(cx, cy, r, z0, h, m, seg=24, rings=5):
        prev = [(cx + r * math.cos(t), cy + r * math.sin(t), z0) for t in np.linspace(0, 2 * math.pi, seg + 1)]
        for k in range(1, rings + 1):
            ph = k / rings * math.pi / 2; rr = r * math.cos(ph); zz = z0 + h * math.sin(ph)
            cur = [(cx + rr * math.cos(t), cy + rr * math.sin(t), zz) for t in np.linspace(0, 2 * math.pi, seg + 1)]
            for i in range(seg): acc.quad(prev[i], prev[i + 1], cur[i + 1], cur[i], m)
            prev = cur
    nrb = 0
    for bd in RF["buildings"]:
        poly = clean(bd["pts"])
        if len(poly) < 3: continue
        area = abs(area2(poly))
        if area < 9 or astra_covers(web(*np.mean(poly, 0)), 1.0): continue
        sv = SURV.get(str(bd["id"])); rng = random.Random(bd["id"]); g0, g1 = bd["g0"], bd["g1"]
        per = sum(math.dist(poly[i], poly[(i + 1) % len(poly)]) for i in range(len(poly)))
        if bd["id"] == 995748184:   # University of Idaho CdA / Harbor Center (photos: U of I, KHQ): three glass tiers stepping back from the river,
            P = np.array(poly); c = P.mean(0); ev, evec = np.linalg.eigh(np.cov((P - c).T)); ax = evec[:, 1]; sd = np.array([-ax[1], ax[0]])   # long axis
            if sd[0] > 0: sd = -sd                      # sd points riverward (west)
            ua = (P - c) @ ax; us = (P - c) @ sd; a0, a1, s0, s1 = ua.min(), ua.max(), us.min(), us.max()
            def rect(sa, sb, ia):
                return [tuple(c + ax * a + sd * b) for a, b in ((a0 + ia, sa), (a1 - ia, sa), (a1 - ia, sb), (a0 + ia, sb))]
            z = g1; brk = [0.0, 9.0, 17.0]
            for k, cut in enumerate(brk):                 # each tier set back 8-9 m from the river face, ends pulled in a little
                tp = rect(s0, s1 - cut, k * 4.0); tp = tp if area2(tp) > 0 else tp[::-1]
                civic(acc, tp, (g0 - 1.5) if k == 0 else z - 0.25, z - 0.25, dict(floors=1, fh=4.0, wall="stucco_white", roof="flat", roof_mat="metal_charcoal", win="curtain"), rng)
                z += 4.0 + 0.5
            pile = mat_flat("piling_wood", (64, 54, 44), 0.9); L = a1 - a0
            for t in np.arange(a0 + 3, a1 - 3, 7.0):     # old pile rows on the water in front of it
                for off in (4.0, 9.0):
                    q = c + ax * t + sd * (s1 + off); acc.cyl(q[0], q[1], 0.18, -1.5, 1.6 + 0.3 * math.sin(t), pile, 8)
            add_hull(g, "University of Idaho Coeur d'Alene", "building", poly, g0, z + 1.0); nrb += 1
            continue
        if 4 * math.pi * area / per ** 2 > 0.82:
            cx, cy = np.mean(poly, 0); r = math.sqrt(area / math.pi); eave = sv["eave"] if sv else 6.0
            acc.cyl(cx, cy, r, g0 - 0.4, g1 + eave, cm[0], 28)
            lum = sum(sv["roof_rgb"]) / 3 if sv else 0.5
            if lum > 0.68: dome(cx, cy, r, g1 + eave, max(1.5, min(r * 0.45, (sv["ridge"] - eave) if sv else 3.0)), mat_flat("digester_dome", (232, 232, 228), 0.5))
            else: acc.cyl(cx, cy, r + 0.15, g1 + eave, g1 + eave + 0.35, trim_dark(), 28)
            top = g1 + eave + 3
        elif sv and sum(sv["roof_rgb"]) / 3 > 0.74 and area > 200:
            top = civic(acc, poly, g0, g1, fit_height(dict(floors=1, fh=4.2, wall=rng.choice(("stucco_grey", "stucco_tan", "concrete_light")), roof="flat", roof_mat="gravel_membrane", win="ribbon"), sv), rng)
        elif area > 350:
            sp = dict(floors=1, fh=4.0, wall=rng.choice(("stucco_tan", "stucco_grey", "siding_grey", "brick_brown")), roof="gable", roof_mat=roof_from_rgb(sv["roof_rgb"]) if sv else "metal_grey", pitch=16, win="ribbon")
            top = civic(acc, poly, g0, g1, fit_height(sp, sv), rng)
        else:
            ht = dict(bd["tags"])
            if sv: ht["_eave"] = sv["eave"]; ht["_roof"] = roof_from_rgb(sv["roof_rgb"])
            top = house(acc, poly, g0, g1, rng, ht, area)
        add_hull(g, bd["tags"].get("name") or "riverfront-%d" % bd["id"], "building", poly, g0, top); nrb += 1
    print("RIVERFRONT wall runs", nwall, "clarifiers", len(RF["clarifiers"]), "buildings", nrb)

# ---- finish: build objects, master blend, export ---------------------------------------------------------------------------------------------
objs = {}
for name, g in GROUPS.items():
    if not g["acc"].v: continue
    objs[name] = g["acc"].build(g["coll"])
    print("GROUP", name, "faces", len(g["acc"].f), "mats", len(g["acc"].mats), "hulls", len(g["hulls"]))
if not only:
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "cda_west_master.blend"), compress=True)

os.makedirs(OUT, exist_ok=True)
stage = bpy.data.collections.new("stage"); scene.collection.children.link(stage)
for name, ob in objs.items():
    me = ob.data.copy(); me.transform(TO_UNITY)
    o2 = bpy.data.objects.new(ob.name + "_u", me); stage.objects.link(o2)
    bpy.ops.object.select_all(action='DESELECT'); o2.select_set(True); bpy.context.view_layer.objects.active = o2
    path = os.path.join(OUT, "cda-west-%s.glb" % name)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=False, export_materials='EXPORT',
                              export_image_format='AUTO', export_cameras=False, export_lights=False, export_animations=False, export_extras=False,
                              export_texcoords=True, export_normals=True)
    json.dump(dict(version=1, affine=AFF, hulls=GROUPS[name]["hulls"]), open(os.path.join(OUT, "cda-west-%s.json" % name), "w"))
    print("WROTE", path, len(GROUPS[name]["hulls"]), "hulls")
