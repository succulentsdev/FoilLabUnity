# bake_hull_wake.py - simulate one Hobie 16 hull running through still water (Blender Mantaflow FLIP + secondary
# foam/spray/bubble particles) and dump the foam point clouds per frame, for baking into a Unity wake cache.
#
#   blender.exe -b --factory-startup --python Tools/WakeBake/bake_hull_wake.py -- --speed 4.5 --res 640 --out D:/FoilLabWakeBake/u45
#   stages: --stage sim (bake the fluid), --stage extract (frames -> points.npz), --stage all (default)
#
# Layout (Blender axes, metres): +X is the hull's direction of travel, Y lateral (hull centreline y = 0), Z up,
# still water at z = 0. The hull starts with its stern at X0 and runs at constant speed. The stretch of water
# x in [XS, XS + P] (the "slab") is what gets recorded: the whole hull passes over it at steady speed, then the
# hull is lifted clear 2 m beyond it so the slab can age for AGE seconds without the hull stopping in the water.
# make_wake_cache.py turns the dump into "foam at distance x along the track, t seconds after the stern passed".
import bpy, bmesh, sys, os, math, json, time
import numpy as np

def arg(name, default, cast=float):
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    return cast(a[a.index(name) + 1]) if name in a else default

U     = arg("--speed", 4.5)          # m/s
RES   = arg("--res", 256, int)       # cells along the longest side
OUT   = arg("--out", "D:/FoilLabWakeBake/test", str)
STAGE = arg("--stage", "all", str)
FPS   = arg("--fps", 30, int)
AGE   = arg("--age", 3.0)            # s the slab is recorded for after the stern leaves it
P     = arg("--slab", 5.0)           # m, recorded length of track
WIDTH = arg("--width", 2.6)          # m, domain width
DRAFT = arg("--draft", 0.24)         # m, keel depth amidships

HULL_L, HALF_BEAM, DECK = 5.04, 0.15, 0.33   # Hobie 16 hull: length, max half beam at the waterline region, deck above water
ROCKER = 0.18                                  # keel rise at bow and stern (BoatClasses.Hobie16 RockerBow / RockerStern)
X0, XS = 0.4, 6.0                              # stern start; slab start (0.56 m ahead of the bow's start)
LIFT_AT = XS + P + 2.0                         # stern x where the hull starts lifting out
LX = LIFT_AT + HULL_L + 0.6
DEPTH, AIR = 0.45, 0.45
T_END = (XS + P - X0) / U + AGE
FRAMES = int(math.ceil(T_END * FPS)) + 1
os.makedirs(OUT, exist_ok=True)

def hull_mesh():
    """Closed lofted hull, stern at x = 0, bow at x = HULL_L, centreline y = 0, waterline z = 0."""
    bm = bmesh.new()
    ns, nr = 41, 14
    rings = []
    for i in range(ns):
        s = i / (ns - 1)                       # 0 stern .. 1 bow
        x = s * HULL_L
        xi = 2 * s - 1
        keel = -DRAFT + ROCKER * xi * xi
        # plan form: transom 55% of max beam, max at 45% from the stern, fine entry
        if s < 0.45: b = HALF_BEAM * (0.55 + 0.45 * math.sin(0.5 * math.pi * s / 0.45))
        else:        b = HALF_BEAM * max(0.0, 1 - ((s - 0.45) / 0.55) ** 2.2) ** 0.8
        b = max(b, 0.012)
        ring = []
        for k in range(nr):                    # port deck edge -> keel -> starboard deck edge, then deck closes it
            a = k / (nr - 1) * 2 - 1           # -1..1
            y = b * math.copysign(abs(a) ** 0.55, a)    # U/V section: width^(1/0.55) ~ depth
            z = keel + (DECK - keel) * abs(a) ** 1.0
            ring.append(bm.verts.new((x, y, z)))
        rings.append(ring)
    for i in range(ns - 1):
        for k in range(nr - 1):
            bm.faces.new((rings[i][k], rings[i + 1][k], rings[i + 1][k + 1], rings[i][k + 1]))
        bm.faces.new((rings[i][nr - 1], rings[i + 1][nr - 1], rings[i + 1][0], rings[i][0]))   # deck
    bm.faces.new(list(reversed(rings[0])))     # transom
    bm.faces.new(rings[-1])                    # stem
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Hull")
    bm.to_mesh(me); bm.free()
    return me

def box(name, lo, hi):
    bpy.ops.mesh.primitive_cube_add(size=1)
    o = bpy.context.active_object
    o.name = name
    o.scale = tuple(h - l for l, h in zip(lo, hi))
    o.location = tuple(0.5 * (l + h) for l, h in zip(lo, hi))
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return o

def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = FPS
    sc.frame_start, sc.frame_end = 1, FRAMES
    sc.unit_settings.system = 'METRIC'

    dom = box("Domain", (0, -WIDTH / 2, -DEPTH), (LX, WIDTH / 2, AIR))
    md = dom.modifiers.new("Fluid", 'FLUID'); md.fluid_type = 'DOMAIN'
    d = md.domain_settings
    d.domain_type = 'LIQUID'
    d.resolution_max = RES
    d.use_adaptive_timesteps = True
    d.cfl_condition = 4.0
    d.timesteps_min, d.timesteps_max = 2, 12
    d.cache_type = 'ALL'
    d.cache_directory = os.path.join(OUT, "cache")
    d.cache_frame_start, d.cache_frame_end = 1, FRAMES
    d.use_mesh = False
    d.particle_radius = 1.0
    d.particle_number = 2
    # secondary (whitewater) particles: separate systems so foam, spray and bubbles can be told apart
    d.use_spray_particles = True
    d.use_foam_particles = True
    d.use_bubble_particles = True
    d.sndparticle_combined_export = 'OFF'
    d.sndparticle_boundary = 'DELETE'
    d.sndparticle_life_min, d.sndparticle_life_max = 2.0, 6.0
    d.sndparticle_sampling_wavecrest = int(arg("--crest", 20, int))
    d.sndparticle_sampling_trappedair = int(arg("--air", 6, int))
    # potentials are in m/s-ish solver units: a 0.3 m-beam hull at 4.5 m/s is a small disturbance next to the
    # ship-scale defaults, so the thresholds come down
    d.sndparticle_potential_min_wavecrest, d.sndparticle_potential_max_wavecrest = 1.0, 6.0
    d.sndparticle_potential_min_trappedair, d.sndparticle_potential_max_trappedair = 3.0, 20.0
    d.sndparticle_potential_min_energy, d.sndparticle_potential_max_energy = 0.2, 3.0
    d.sndparticle_bubble_buoyancy = 2.0
    d.sndparticle_bubble_drag = 0.6
    d.sndparticle_potential_radius = 2
    d.sndparticle_update_radius = 2

    water = box("Water", (0, -WIDTH / 2, -DEPTH), (LX, WIDTH / 2, 0.0))
    mw = water.modifiers.new("Fluid", 'FLUID'); mw.fluid_type = 'FLOW'
    mw.flow_settings.flow_type = 'LIQUID'
    mw.flow_settings.flow_behavior = 'GEOMETRY'

    hull = bpy.data.objects.new("Hull", hull_mesh())
    sc.collection.objects.link(hull)
    mh = hull.modifiers.new("Fluid", 'FLUID'); mh.fluid_type = 'EFFECTOR'
    e = mh.effector_settings
    e.effector_type = 'COLLISION'
    e.use_plane_init = False
    e.surface_distance = 0.0
    e.subframes = 4
    # steady run, then lift clear (still moving forward) once the stern is LIFT_AT
    f_lift = 1 + (LIFT_AT - X0) / U * FPS
    f_up = f_lift + 0.5 * FPS
    for f, x, z in ((1, X0, 0.0), (f_lift, LIFT_AT, 0.0), (f_up, LIFT_AT + 0.5 * U * 0.5, 1.3), (FRAMES + 1, LIFT_AT + 0.5 * U * 0.5, 1.3)):
        hull.location = (x, 0.0, z)
        hull.keyframe_insert("location", frame=f)
    for fc in hull.animation_data.action.fcurves if hasattr(hull.animation_data.action, "fcurves") else []:
        for kp in fc.keyframe_points: kp.interpolation = 'LINEAR'
    try:   # Blender 4.4+/5.x layered actions
        for layer in hull.animation_data.action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    for fc in bag.fcurves:
                        for kp in fc.keyframe_points: kp.interpolation = 'LINEAR'
    except Exception as ex:
        print("fcurve linearise:", ex)

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "wake.blend"))
    return dom

def meta():
    return dict(speed=U, res=RES, fps=FPS, age=AGE, slab=P, width=WIDTH, x0=X0, xs=XS, lx=LX, frames=FRAMES,
                hull_length=HULL_L, half_beam=HALF_BEAM, draft=DRAFT, cell=LX / RES)

def sim():
    dom = build()
    bpy.context.view_layer.objects.active = dom
    dom.select_set(True)
    t = time.time()
    print("BAKE start: res", RES, "cell %.3f m" % (LX / RES), "frames", FRAMES, "domain %.1f x %.1f x %.1f" % (LX, WIDTH, DEPTH + AIR), flush=True)
    bpy.ops.fluid.bake_all()
    print("BAKE done in %.0f s" % (time.time() - t), flush=True)
    bpy.ops.wm.save_mainfile()

def extract():
    if STAGE == "extract": bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, "wake.blend"))
    sc = bpy.context.scene
    dom = bpy.data.objects["Domain"]
    frames = {}
    kinds = {}
    for f in range(1, FRAMES + 1):
        sc.frame_set(f)
        ev = dom.evaluated_get(bpy.context.evaluated_depsgraph_get())
        for ps in ev.particle_systems:
            kind = ps.settings.type
            if kind not in ('FOAM', 'SPRAY', 'BUBBLE'): continue   # not the FLIP liquid itself (millions)
            n = len(ps.particles)
            if n == 0: continue
            loc = np.empty(n * 3, np.float32); ps.particles.foreach_get("location", loc)
            vel = np.empty(n * 3, np.float32); ps.particles.foreach_get("velocity", vel)
            alive = np.empty(n, np.int32); ps.particles.foreach_get("alive_state", alive)
            keep = alive == 3 if (alive == 3).any() else np.ones(n, bool)     # 'ALIVE' enum value 3
            loc = loc.reshape(-1, 3)[keep]; vel = vel.reshape(-1, 3)[keep]
            ok = np.isfinite(loc).all(1) & (np.abs(loc).max(1) < 1e4) & ~((loc == 0).all(1))
            ok &= (loc[:, 0] > XS - 0.6) & (loc[:, 0] < XS + P + 0.6)      # only the recorded slab (plus a margin)
            frames["%s_%04d" % (kind, f)] = np.concatenate([loc[ok], vel[ok]], 1)
            kinds[kind] = kinds.get(kind, 0) + int(ok.sum())
        if f % 10 == 0: print("extract frame", f, {k: v for k, v in kinds.items()}, flush=True)
    np.savez_compressed(os.path.join(OUT, "points.npz"), **frames)
    with open(os.path.join(OUT, "meta.json"), "w") as fh: json.dump(dict(meta(), totals=kinds), fh, indent=1)
    print("EXTRACT done", kinds, flush=True)

if STAGE in ("sim", "all"): sim()
if STAGE in ("extract", "all"): extract()
