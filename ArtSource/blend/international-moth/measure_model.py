"""Measure the Moth master (reusable). blender --background <blend> --python measure_model.py -- <out.json>
Reports the dimensions used in the AUDIT tables plus per-object origins / tri counts / materials."""
import bpy, json, sys, math, bmesh
from mathutils import Vector as V
out = sys.argv[sys.argv.index("--") + 1]
OBJ = bpy.data.objects
def wv(o): return [o.matrix_world @ v.co for v in o.data.vertices]
def bbox(names):
    vs = [p for n in names for p in wv(OBJ[n])]
    return [min(p[i] for p in vs) for i in range(3)], [max(p[i] for p in vs) for i in range(3)]
R = {}
mn, mx = bbox(["Hull"]); R["hull_LOA"] = mx[0] - mn[0]; R["hull_beam"] = mx[1] - mn[1]; R["hull_depth"] = mx[2] - mn[2]
ys = []
for o in OBJ:
    if o.type == "MESH" and o.name.startswith(("Rack_", "Trampoline", "UPG_Rack", "UPG_Tramp", "UPG_Chainplate", "UPG_Strap", "Deck_Hiking")):
        ys += [p.y for p in wv(o)]
R["overall_beam"] = max(ys) - min(ys)
mn, mx = bbox(["Mast_Reference"]); R["mast_length"] = mx[2] - mn[2]
mn, mx = bbox(["Boom_Reference"]); R["boom_length"] = mx[0] - mn[0]
sail = OBJ["Mainsail_Reference"]; me = sail.data
vs = wv(sail); R["sail_bbox_z"] = [min(p.z for p in vs), max(p.z for p in vs)]
# luff: along the mast axis between lowest and highest sail vertex nearest the mast
luff_pts = [p for p in vs if abs(p.y) < 0.01 and abs(p.x - (0.717 - 0.05223 * (p.z - 0.368))) < 0.01]
R["sail_luff"] = (max(p.z for p in luff_pts) - min(p.z for p in luff_pts)) / math.cos(math.atan(0.05223))
# area: front/back shells -> total polygon area minus rim, /2 ; plus planform area of the front surface projected on the chord plane (approx = mesh area/2)
tot = 0
for p in me.polygons: tot += p.area * (sail.matrix_world.to_scale()[0] ** 2)
R["sail_area_mesh_one_side"] = tot / 2
# foils
def span_chord(main, flap):
    a, b = wv(OBJ[main]), wv(OBJ[flap])
    allp = a + b
    span = max(p.y for p in allp) - min(p.y for p in allp)
    root = [p for p in allp if abs(p.y) < 0.012 and abs(p.z - sum(q.z for q in allp) / len(allp)) < 0.03]
    # root chord outside the fuselage: use |y| in 0.06..0.10
    rr = [p for p in allp if 0.055 < abs(p.y) < 0.10]
    chord_root = max(p.x for p in rr) - min(p.x for p in rr)
    thick = max(p.z for p in rr) - min(p.z for p in rr)
    # mean chord by binning
    bins = 40; ymax = max(abs(p.y) for p in allp); acc = 0
    for k in range(bins):
        y0 = -ymax + 2 * ymax * k / bins; y1 = y0 + 2 * ymax / bins
        s = [p for p in allp if y0 <= p.y < y1]
        if s: acc += (max(p.x for p in s) - min(p.x for p in s)) * (y1 - y0)
    return span, chord_root, thick, acc / span
for k, (m, f) in {"main": ("Foil_Main", "Foil_Flap_Main"), "rudder": ("Foil_Rudder", "Foil_Flap_Rudder")}.items():
    s, c, t, mc = span_chord(m, f)
    R[k + "_foil_span"] = s; R[k + "_foil_root_chord"] = c; R[k + "_foil_mean_chord"] = mc; R[k + "_foil_thickness_root"] = t; R[k + "_foil_t_over_c_root"] = t / c
    fl = wv(OBJ[f]); R[k + "_flap_chord_root"] = max(p.x for p in fl if 0.055 < abs(p.y) < 0.10) - min(p.x for p in fl if 0.055 < abs(p.y) < 0.10)
for k, n, zc in (("main_strut", "Daggerboard", -0.6), ("rudder_strut", "Rudder", -0.5)):
    s = [p for p in wv(OBJ[n]) if abs(p.z - zc) < 0.2]
    # use the ring nearest the requested z
    zs = sorted(set(round(p.z, 4) for p in wv(OBJ[n]))); z0 = min(zs, key=lambda z: abs(z - zc))
    r = [p for p in wv(OBJ[n]) if abs(p.z - z0) < 1e-3]
    R[k + "_chord"] = max(p.x for p in r) - min(p.x for p in r); R[k + "_thickness"] = max(p.y for p in r) - min(p.y for p in r)
mn, mx = bbox(["Daggerboard"]); R["main_strut_below_hull"] = -0.054 - mn[2]
mn, mx = bbox(["Rudder"]); R["rudder_strut_total"] = mx[2] - mn[2]
w = wv(OBJ["Wand"]); p0 = OBJ["Pivot_Wand"].matrix_world.translation
R["wand_length_pivot_to_paddle_tip"] = max((p - p0).length for p in wv(OBJ["Wand_Paddle"]))
R["wand_rod_length"] = max((p - p0).length for p in w)
mn, mx = bbox(["Tiller"]); R["tiller_reach_from_stock"] = OBJ["Pivot_Rudder"].matrix_world.translation.x - mn[0] if False else (mx[0] - mn[0])
gx = [p.x for n in OBJ.keys() if n.startswith("Gantry") for p in wv(OBJ[n])]; R["gantry_aft_of_transom"] = -1.6775 - min(gx)
mn, mx = bbox(["Bowsprit"]); R["bowsprit_length_ahead_of_stem"] = mx[0] - 1.6775
R["mast_station_from_bow"] = 1.6775 - OBJ["Pivot_Mast"].matrix_world.translation.x
R["main_foil_station_from_bow"] = 1.6775 - OBJ["Pivot_Centerboard"].matrix_world.translation.x
R["rudder_stock_aft_of_transom"] = 1.6775 + OBJ["Pivot_Rudder"].matrix_world.translation.x * -1 - 3.355 if False else -(OBJ["Pivot_Rudder"].matrix_world.translation.x + 1.6775)
objs = []; tot = 0; tot_all = 0
for o in OBJ:
    d = {"name": o.name, "type": o.type, "parent": o.parent.name if o.parent else None, "collections": [c.name for c in o.users_collection],
         "origin_world": [round(v, 4) for v in o.matrix_world.translation], "rot_euler_deg": [round(math.degrees(a), 2) for a in o.matrix_world.to_euler()],
         "scale": [round(v, 4) for v in o.matrix_world.to_scale()]}
    if o.type == "MESH":
        o.data.calc_loop_triangles(); d["tris"] = len(o.data.loop_triangles); d["materials"] = [m.name if m else None for m in o.data.materials]
        d["modifiers"] = [m.type for m in o.modifiers]
        vs = wv(o); d["bbox_min"] = [round(min(p[i] for p in vs), 4) for i in range(3)]; d["bbox_max"] = [round(max(p[i] for p in vs), 4) for i in range(3)]
        d["size"] = [round(d["bbox_max"][i] - d["bbox_min"][i], 4) for i in range(3)]
        tot_all += d["tris"]
        if any(c.name == "EXPORT_HULL" for c in o.users_collection): tot += d["tris"]
    objs.append(d)
R["export_hull_tris"] = tot; R["scene_tris"] = tot_all
R["materials"] = sorted(m.name for m in bpy.data.materials if m.users)
R = {k: (round(v, 4) if isinstance(v, float) else v) for k, v in R.items()}
json.dump({"derived": R, "objects": objs}, open(out, "w"), indent=1)
print(json.dumps(R, indent=1))
