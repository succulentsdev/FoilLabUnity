"""Measure the 18ft Skiff model against dimensions.json. READ-ONLY on the .blend.

  D:/Blender/blender.exe -b <file.blend> -P measure_model.py -- <out measurements.json> [dimensions.json]

Frame: +X bow, +Y port, +Z up, Z=0 waterline. Parts are found by name pattern (case-insensitive, first match wins,
objects in REFS/SCRATCH ignored), so renamed parts degrade to `null` instead of crashing. Keys equal the ids in
dimensions.json; when that file is found each measurement also gets target, error_pct and flag (>3% off).
Everything is measured in world space after modifiers (evaluated mesh).
"""
import bpy, sys, os, json, math, re
from mathutils import Vector
from mathutils.bvhtree import BVHTree

IGNORE = ("REFS", "SCRATCH")


def find(*patterns):
    """first visible mesh object whose name matches any regex pattern (tried in order)."""
    objs = [o for o in bpy.data.objects if o.type == "MESH" and not any(c.name in IGNORE for c in o.users_collection)]
    for p in patterns:
        r = re.compile(p, re.I)
        for o in sorted(objs, key=lambda o: o.name):
            if r.search(o.name): return o
    return None


def verts(o):
    dg = bpy.context.evaluated_depsgraph_get(); eo = o.evaluated_get(dg); me = eo.to_mesh()
    mw = eo.matrix_world
    vs = [mw @ v.co for v in me.vertices]
    tris = [(p.vertices[:], p.material_index, p.area) for p in me.polygons]
    eo.to_mesh_clear()
    return vs, tris


def bbox(vs):
    if not vs: return None
    return [min(v[i] for v in vs) for i in range(3)], [max(v[i] for v in vs) for i in range(3)]


def r(x, n=3): return None if x is None else round(float(x), n)


def hull2d(pts):
    pts = sorted(set(pts))
    if len(pts) < 3: return pts
    def cross(o, a, b): return (a[0]-o[0])*(b[1]-o[1]) - (a[1]-o[1])*(b[0]-o[0])
    lo = []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    up = []
    for p in reversed(pts):
        while len(up) >= 2 and cross(up[-2], up[-1], p) <= 0: up.pop()
        up.append(p)
    return lo[:-1] + up[:-1]


def poly_area(h):
    return abs(sum(h[i][0]*h[(i+1) % len(h)][1] - h[(i+1) % len(h)][0]*h[i][1] for i in range(len(h)))) / 2


def sail_dims(o):
    """head/tack/clew by extremes in the sail plane; area = convex-hull area of the verts projected onto the sail's mean plane."""
    vs, _ = verts(o)
    if not vs: return {}
    head = max(vs, key=lambda v: v.z)
    xmin = min(v.x for v in vs); xmax = max(v.x for v in vs); xr = xmax - xmin
    # luff side = the end of the sail nearest the mast/forestay (fwd = larger x); tack = lowest vert within 12% of the fwd edge
    fwd = [v for v in vs if v.x >= xmax - 0.12 * xr]
    tack = min(fwd, key=lambda v: v.z)
    low = [v for v in vs if v.z < tack.z + 0.25 * (head.z - tack.z)]
    clew = min(low, key=lambda v: v.x)
    # plane basis: u along luff (tack->head), w = in-plane perpendicular toward the clew
    u = (head - tack).normalized()
    c = Vector((0, 0, 0))
    for v in vs: c += v
    c /= len(vs)
    # sail normal ~ mostly +-Y; build basis from u and the clew-tack vector
    w0 = (clew - tack); w = (w0 - u * w0.dot(u))
    w = w.normalized() if w.length > 1e-6 else Vector((1, 0, 0))
    pts = [((v - tack).dot(u), (v - tack).dot(w)) for v in vs]
    h = hull2d(pts)
    return dict(luff=(head - tack).length, foot=(clew - tack).length, leech=(head - clew).length, area=poly_area(h),
                head=tuple(round(x, 3) for x in head), tack=tuple(round(x, 3) for x in tack), clew=tuple(round(x, 3) for x in clew),
                zmin=min(v.z for v in vs), zmax=head.z)


def main():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not a:
        print("usage: -- <out.json> [dimensions.json]"); return
    out_path = os.path.abspath(a[0])
    dim_path = os.path.abspath(a[1]) if len(a) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "dimensions.json")
    M = {}
    names = {"objects": sorted(o.name for o in bpy.data.objects if o.type == "MESH")}

    # ---- hull
    hull = find(r"^hull$", r"hull", r"export_hull")
    deck_z_at = lambda x, y=0.0: None
    if hull:
        hv, _ = verts(hull); lo, hi = bbox(hv)
        M["hull.length"] = hi[0] - lo[0]
        M["hull.beam"] = hi[1] - lo[1]
        M["hull.depth"] = hi[2] - lo[2]
        M["hull.keel_z"] = lo[2]
        M["hull.sheer_max_z"] = hi[2]
        M["hull.stem_x"] = hi[0]; M["hull.transom_x"] = lo[0]
        # BVH raycast for deck / bottom height at stations
        dg = bpy.context.evaluated_depsgraph_get(); eo = hull.evaluated_get(dg); me = eo.to_mesh()
        bvh = BVHTree.FromPolygons([eo.matrix_world @ v.co for v in me.vertices], [p.vertices[:] for p in me.polygons])
        eo.to_mesh_clear()
        def deck_z(x, y=0.0):
            h = bvh.ray_cast(Vector((x, y, 5.0)), Vector((0, 0, -1)))
            return h[0].z if h and h[0] else None
        def bottom_z(x, y=0.0):
            h = bvh.ray_cast(Vector((x, y, -5.0)), Vector((0, 0, 1)))
            return h[0].z if h and h[0] else None
        deck_z_at = deck_z
        M["hull.deck_z_stem"] = deck_z(hi[0] - 0.15); M["hull.deck_z_mid"] = deck_z(0.0); M["hull.deck_z_transom"] = deck_z(lo[0] + 0.15)
        M["hull.keel_z_mid"] = bottom_z(0.0)
        # beam (full width) at 25/50/75% from stem: widest y hit by horizontal rays at 12 heights
        def beam_at(x):
            best = None
            for k in range(12):
                z = lo[2] + (hi[2] - lo[2]) * (k + 0.5) / 12
                h1 = bvh.ray_cast(Vector((x, 5.0, z)), Vector((0, -1, 0))); h2 = bvh.ray_cast(Vector((x, -5.0, z)), Vector((0, 1, 0)))
                if h1 and h1[0] and h2 and h2[0]:
                    w = h1[0].y - h2[0].y; best = w if best is None else max(best, w)
            return best
        for tag, f in (("25", 0.25), ("50", 0.5), ("75", 0.75)):
            M["hull.beam_at_%s_pct" % tag] = beam_at(hi[0] - f * (hi[0] - lo[0]))
        # forefoot: keel rise at 0.7 m aft of stem and bow profile slope near the stem
        zb = bottom_z(hi[0] - 0.7); M["hull.stem_to_keel_rise_0p7"] = (zb - lo[2]) if zb is not None else None
        # stem rake: x of the stem where horizontal centreline rays enter, at keel+0.30 and 0.15 m below the deck edge
        def stem_x_at(z):
            h = bvh.ray_cast(Vector((9.0, 0, z)), Vector((-1, 0, 0))); return h[0].x if h and h[0] else None
        z1, z2 = lo[2] + 0.30, M["hull.deck_z_stem"] - 0.10
        x1, x2 = stem_x_at(z1), stem_x_at(z2)
        if x1 is not None and x2 is not None and z2 > z1:
            M["hull.stem_rake_deg"] = math.degrees(math.atan2(x2 - x1, z2 - z1))   # + = leaning forward going up
            M["hull.stem_x_low"] = x1
    # ---- wings / racks
    wings = find(r"^wings?$", r"wing", r"rack")
    if wings:
        wv, _ = verts(wings); lo, hi = bbox(wv)
        M["wings.reach_each_side"] = max(abs(lo[1]), abs(hi[1])); M["wings.tip_to_tip"] = hi[1] - lo[1]
        M["wings.fore_aft_length"] = hi[0] - lo[0]; M["wings.x_fwd"] = hi[0]; M["wings.x_aft"] = lo[0]
        M["wings.z_min"] = lo[2]; M["wings.z_max"] = hi[2]
        M["wings.vertical_thickness"] = hi[2] - lo[2]
        # outer tube radius: thickness of vertical extent of verts within 3 cm of max |y|
        ys = [v for v in wv if abs(v.y) > hi[1] - 0.05]
        M["wings.outboard_tip_z_span"] = (max(v.z for v in ys) - min(v.z for v in ys)) if ys else None
        M["wings.tube_count_hint_polys"] = len(wings.data.polygons)
    tramp = find(r"tramp", r"net", r"mesh")
    if tramp:
        tv, _ = verts(tramp); lo, hi = bbox(tv)
        M["tramp.reach"] = max(abs(lo[1]), abs(hi[1])); M["tramp.fore_aft"] = hi[0] - lo[0]
        M["tramp.z_thickness"] = hi[2] - lo[2]; M["tramp.polys"] = len(tramp.data.polygons)
    # ---- chainplates
    cp = find(r"chainplate")
    if cp:
        cv, _ = verts(cp); lo, hi = bbox(cv)
        M["chainplates.span"] = hi[1] - lo[1]; M["chainplates.x"] = (lo[0] + hi[0]) / 2
    # ---- bowsprit / prod
    stem_x = M.get("hull.stem_x")
    bs = find(r"^bowsprit", r"bowsprit", r"sprit")
    if bs and stem_x is not None:
        bv, _ = verts(bs); lo, hi = bbox(bv)
        M["bowsprit.fwd_of_stem"] = hi[0] - stem_x; M["bowsprit.z_tip"] = (lo[2] + hi[2]) / 2
        M["bowsprit.width"] = hi[1] - lo[1]
    prod = find(r"^prod", r"prod", r"spinnaker.?pole", r"pole")
    if prod and stem_x is not None:
        pv, _ = verts(prod); lo, hi = bbox(pv)
        M["prod.tip_fwd_of_stem"] = hi[0] - stem_x; M["prod.length"] = hi[0] - lo[0]
        M["prod.tip_z"] = max(pv, key=lambda v: v.x).z
        tipv = [v for v in pv if v.x > hi[0] - 0.05]
        M["prod.tip_diameter"] = (max(v.z for v in tipv) - min(v.z for v in tipv)) if tipv else None
    bob = find(r"bob", r"strut")
    if bob and stem_x is not None and hull:
        bv, _ = verts(bob); lo, hi = bbox(bv)
        M["bobstay.width"] = hi[1] - lo[1]
        # attach height above keel line at the stem: lowest vertex of the bobstay vs the local hull bottom there
        low = min(bv, key=lambda v: v.z); zb = bottom_z(low.x) if hull else None
        M["bobstay.attach_above_keel"] = (low.z - zb) if zb is not None else (low.z - M["hull.keel_z"])
    # ---- appendages
    cb = find(r"centre.?board", r"center.?board", r"daggerboard", r"^board")
    if cb:
        cv, _ = verts(cb); lo, hi = bbox(cv)
        M["board.below_hull"] = (M.get("hull.keel_z") if M.get("hull.keel_z") is not None else 0) - lo[2]
        M["board.draft_below_wl"] = -lo[2]
        M["board.thickness"] = hi[1] - lo[1]
        # chord at 50 mm above the tip and at the hull-bottom level
        def chord(zc):
            xs = [v.x for v in cv if abs(v.z - zc) < 0.04]; return (max(xs) - min(xs)) if xs else None
        M["board.chord_at_tip"] = chord(lo[2] + 0.1); M["board.chord_at_hull"] = chord(-0.1)
        M["board.x_aft_edge_at_hull"] = (min([v.x for v in cv if abs(v.z + 0.1) < 0.04] or [None]))
    rd = find(r"rudder.?blade", r"rudder")
    if rd:
        rv, _ = verts(rd); lo, hi = bbox(rv)
        M["rudder.depth_below_wl"] = -lo[2]; M["rudder.span_total_z"] = hi[2] - lo[2]
        M["rudder.thickness"] = hi[1] - lo[1]
        xs = [v.x for v in rv if abs(v.z - (lo[2] + 0.1)) < 0.05]; M["rudder.chord_at_tip"] = (max(xs) - min(xs)) if xs else None
        xs = [v.x for v in rv if abs(v.z) < 0.05]; M["rudder.chord_at_wl"] = (max(xs) - min(xs)) if xs else None
        M["rudder.x_centre"] = (lo[0] + hi[0]) / 2
    gantry = find(r"gantry")
    if gantry:
        gv, _ = verts(gantry); lo, hi = bbox(gv); M["gantry.width"] = hi[1] - lo[1]; M["gantry.x_aft"] = lo[0]
    tiller = find(r"^tiller$", r"tiller")
    if tiller:
        tv, _ = verts(tiller); lo, hi = bbox(tv); M["tiller.length"] = hi[0] - lo[0]
    tex = find(r"tiller.?ext")
    if tex:
        tv, _ = verts(tex); lo, hi = bbox(tv); M["tiller_extension.length"] = hi[0] - lo[0]
    # ---- mast
    mast = find(r"^mast$", r"^mast", r"mast")
    mastx0 = None
    if mast:
        mv, _ = verts(mast); lo, hi = bbox(mv)
        M["mast.length"] = hi[2] - lo[2]; M["mast.heel_z"] = lo[2]; M["mast.top_z"] = hi[2]
        sect = lambda z0, z1: [v for v in mv if z0 <= v.z <= z1]
        L = hi[2] - lo[2]
        bot = sect(lo[2], lo[2] + 0.05 * L); tp = sect(hi[2] - 0.05 * L, hi[2])
        mean = lambda pts, i: sum(p[i] for p in pts) / len(pts)
        if bot and tp:
            dx = mean(tp, 0) - mean(bot, 0); dz = mean(tp, 2) - mean(bot, 2)
            M["mast.rake_deg"] = math.degrees(math.atan2(-dx, dz))  # + = raked aft
            M["mast.heel_x"] = mean(bot, 0); mastx0 = mean(bot, 0)
            M["mast.heel_dist_from_stem"] = (stem_x - mastx0) if stem_x is not None else None
        # section dims: chord (x) and width (y) at 10/50/90% height
        for tag, f in (("10", .1), ("50", .5), ("90", .9)):
            z = lo[2] + f * L; s = sect(z - 0.1, z + 0.1)
            if s:
                M["mast.chord_at_%s_pct" % tag] = max(p.x for p in s) - min(p.x for p in s)
                M["mast.width_at_%s_pct" % tag] = max(p.y for p in s) - min(p.y for p in s)
        if hull and mastx0 is not None:
            dz_ = deck_z_at(mastx0)
            M["mast.length_above_deck_at_step"] = (hi[2] - dz_) if dz_ is not None else None
            M["mast.deck_z_at_step"] = dz_
    # ---- boom
    boom = find(r"^boom$", r"boom")
    if boom:
        bv, _ = verts(boom); lo, hi = bbox(bv)
        M["boom.length"] = hi[0] - lo[0]; M["boom.z_mean"] = (lo[2] + hi[2]) / 2; M["boom.x_fwd"] = hi[0]; M["boom.x_aft"] = lo[0]
        M["boom.depth"] = hi[2] - lo[2]; M["boom.width"] = hi[1] - lo[1]
        if mast: M["boom.gooseneck_above_heel"] = M["boom.z_mean"] - M["mast.heel_z"]
    # ---- standing rigging (spreaders / hounds)
    rig = find(r"rig_standing", r"standing", r"shroud", r"rigging")
    spr = find(r"spreader")
    if rig:
        rv, _ = verts(rig); lo, hi = bbox(rv)
        M["rigging.top_z"] = hi[2]; M["rigging.max_half_width"] = max(abs(lo[1]), abs(hi[1]))
        up = [v for v in rv if v.z > 2.0]
        M["rigging.spread_y_above_2m"] = max(abs(v.y) for v in up) if up else None
        # shroud hound height ~ highest vertex with |y| < 0.05 that isn't the forestay (approx): report max z overall
        M["rigging.x_fwd"] = hi[0]
    if spr:
        sv, _ = verts(spr); lo, hi = bbox(sv)
        M["spreaders.span"] = hi[1] - lo[1]; M["spreaders.z"] = (lo[2] + hi[2]) / 2
    # mast-side spreader scan: any horizontal-ish arms sticking out of the mast >0.1 m each side
    if mast:
        arms = [v for v in mv if abs(v.y) > 0.10]
        if arms:
            M["mast.spreader_like_span"] = max(v.y for v in arms) - min(v.y for v in arms)
            M["mast.spreader_like_z"] = sum(v.z for v in arms) / len(arms)
        else:
            M["mast.spreader_like_span"] = 0.0
    # ---- sails
    for key, pats in (("main", (r"sail_main", r"mainsail", r"^main")), ("jib", (r"sail_jib", r"jib", r"headsail"))):
        o = find(*pats)
        if o:
            d = sail_dims(o)
            for k in ("luff", "foot", "leech", "area"): M["sail_%s.%s" % (key, k)] = d.get(k)
            M["sail_%s.head_z" % key] = d.get("zmax"); M["sail_%s.tack_z" % key] = d.get("tack", [None]*3)[2]
            M["sail_%s.polys" % key] = len(o.data.polygons)
    # total upwind area
    if M.get("sail_main.area") is not None and M.get("sail_jib.area") is not None:
        M["sails.upwind_total_area"] = M["sail_main.area"] + M["sail_jib.area"]
    # ---- totals
    allv = []
    for o in bpy.data.objects:
        if o.type == "MESH" and not any(c.name in IGNORE for c in o.users_collection):
            allv += verts(o)[0]
    if allv:
        lo, hi = bbox(allv); M["overall.top_z"] = hi[2]; M["overall.bottom_z"] = lo[2]
        M["overall.x_min"] = lo[0]; M["overall.x_max"] = hi[0]
    M["overall.tri_count"] = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == "MESH" and not any(c.name in IGNORE for c in o.users_collection))

    result = {k: (r(v, 4) if isinstance(v, float) else v) for k, v in M.items()}
    report = {"measured": result, "blend": bpy.data.filepath, "objects": names["objects"]}
    # ---- compare with targets
    if os.path.exists(dim_path):
        D = json.load(open(dim_path, encoding="utf8"))
        items = D["dimensions"] if isinstance(D, dict) and "dimensions" in D else D
        cmp = {}
        for it in items:
            k = it["id"]; t = it.get("target")
            m = result.get(k)
            e = {"target": t, "measured": m, "unit": it.get("unit"), "confidence": it.get("confidence")}
            if isinstance(t, (int, float)) and isinstance(m, (int, float)) and t != 0:
                e["error_pct"] = round(100.0 * (m - t) / abs(t), 2); e["flag"] = abs(e["error_pct"]) > it.get("tol_pct", 3.0)
            elif isinstance(t, (int, float)) and m is None:
                e["flag"] = "unmeasured"
            cmp[k] = e
        report["vs_targets"] = cmp
        report["flagged"] = [k for k, e in cmp.items() if e.get("flag") is True]
        report["unmeasured"] = [k for k, e in cmp.items() if e.get("flag") == "unmeasured"]
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    json.dump(report, open(out_path, "w", encoding="utf8"), indent=1)
    print("WROTE", out_path, "measured", len(result), "flagged", len(report.get("flagged", [])))


main()
