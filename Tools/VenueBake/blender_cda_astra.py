"""Runs INSIDE Blender (see export_cda_astra.py, which calls it): Astra's Sailborne-CDA.blend -> Foil Lab Unity assets.

Writes (to the out dir, default Assets/StreamingAssets/landmarks/cda-astra/):
  cda-astra-structures.glb   every authored building / dock / beach / prop, vertices already in Unity world coordinates
                             (pipeline-local E,N,Z -> the CDA web frame x0.7 -> Unity: X = wx, Y = 0.7 z, Z = -wz; the glb is loaded at the origin)
  cda-astra-trees.glb        the authored Quiet Pine / broadleaf trees, same coordinates
  cda-astra-protos.glb       unit-height prototypes (full + decimated LOD) of the authored trees, for the scatter
  cda-astra-scatter.bytes    the blend's Trees scatter points (web frame) minus the ones the authored trees replace
  cda-astra.json             manifest: affine, footprint hulls (web frame) with a kind each, prototypes, counts

Run from export_cda_astra.py; do not run by hand.
"""
import bpy, bmesh, json, math, re, sys, struct
import numpy as np
from mathutils import Matrix, Vector

argv = sys.argv[sys.argv.index("--") + 1:]
AFF = json.load(open(argv[0]))
OUT = argv[1]
S = 0.7
a, b, c, d, tx, tz = (AFF[k] for k in ("a", "b", "c", "d", "tx", "tz"))   # web wx = aE + bN + tx, wz = cE + dN + tz (already x0.7)
# (E, N, z, 1) -> (-X, -Z, Y) with X = wx, Z = -wz, Y = S z: Blender coordinates that the glTF exporter + glTFast turn into Unity world
TO_UNITY_BLENDER = Matrix(((-a, -b, 0, -tx), (c, d, 0, tz), (0, 0, S, 0), (0, 0, 0, 1)))

SKIP_PREFIX = ("Terrain_", "Water_", "OSM_Roads", "Trees", "Tree_", "Buildings")
SKIP_EXACT = {"CDA_Link_marina-occupancy-review-only"}   # a 37k-tri occupancy sample that overlaps the authored marina rows
# whole words only: a bare "tree" hit "street" and "pine" hit "spine" (11th Street canopies / West Head tower / public-spine enclosure / guideposts landed in the trees glb)
TREE_RE = re.compile(r"(?<![a-z])(pine|conifers?|deciduous|broadleaf|trees?)(?![a-z])", re.I)
DOCK_RE = re.compile(r"(dock|slip|marina|float|pier|boardwalk|landing|gangway|guidepost|bridge|arch|ramp|cover|cedars|restaurant|bw_|seaplane|blackwell|hagadone_m)", re.I)
GROUND_RE = re.compile(r"(sand|beach|promenade|steps|walk|green|stone|fence|return|waterline)", re.I)


def kind_of(owner_name, coll_name):
    n = owner_name + " " + coll_name
    if TREE_RE.search(n): return "tree"
    if DOCK_RE.search(n): return "dock"
    if GROUND_RE.search(n): return "ground"
    return "building"


def web(E, N): return (a * E + b * N + tx, c * E + d * N + tz)


dg = bpy.context.evaluated_depsgraph_get()
stage = bpy.data.collections.new("astra_stage"); bpy.context.scene.collection.children.link(stage)
objs = {"structures": [], "trees": []}
hulls = []
n_inst = 0


def hull2d(pts):
    pts = sorted(set(map(tuple, np.round(pts, 2).tolist())))
    if len(pts) <= 2: return pts
    def cross(o, p, q): return (p[0] - o[0]) * (q[1] - o[1]) - (p[1] - o[1]) * (q[0] - o[0])
    lo = []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    up = []
    for p in reversed(pts):
        while len(up) >= 2 and cross(up[-2], up[-1], p) <= 0: up.pop()
        up.append(p)
    return lo[:-1] + up[:-1]



_flat = {}


def flatten_big_textures(me):
    """A few roof materials sample the 8192 px terrain imagery (core_texture, 100 MB as a png): swap them for a flat colour of its average."""
    for i, mat in enumerate(me.materials):
        if mat is None or not mat.use_nodes: continue
        big = [n.image for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image and max(n.image.size) >= 4096]
        if not big: continue
        key = mat.name
        if key not in _flat:
            im = big[0].copy(); im.scale(64, 64)
            px = np.array(im.pixels[:], np.float32).reshape(-1, 4); col = px[:, :3].mean(0)
            bpy.data.images.remove(im)
            fm = bpy.data.materials.new("astra_flat_" + key); fm.use_nodes = True
            bsdf = fm.node_tree.nodes.get("Principled BSDF")
            bsdf.inputs["Base Color"].default_value = (float(col[0]), float(col[1]), float(col[2]), 1.0); bsdf.inputs["Roughness"].default_value = 0.85
            _flat[key] = fm
        me.materials[i] = _flat[key]


# ---- materials -------------------------------------------------------------------------------------------------------------------
# The glTF exporter only follows Base Color -> (Image Texture | constant). Astra's blend has two other kinds of material, both of which exported
# as Blender's default 0.8 grey (plain white in game):
#   A. Base Color left at the Principled default 0.8 while the intended colour lives in the material's viewport colour (mat.diffuse_color)
#   B. procedural Base Color (noise -> colour ramp, brick, math/mix stacks) with no image: baked here to a 512 px texture on a 4 m tile
#      and box-projected (world metres / 4) onto the faces that use it.
GLASS_RE = re.compile(r"(glaz|glass|window|transom|pane|clerestor)", re.I)
METAL_RE = re.compile(r"(copper|galvan|steel|alum|iron|bronze|rail|hood|coping)", re.I)
ROOF_RE = re.compile(r"(roof|shingle|slate|membrane|gravel)", re.I)
TILE_M, BAKE_PX = 4.0, 512
GROUND_LIFT = 0.10
_tile = {}      # local material name -> (u metres, v metres) per texture repeat
_fixed = {}      # material name -> ("flat"|"tex"|"ok", ...)
_stats = {"flat": 0, "tex": 0, "ok": 0, "glass": 0}


def _upstream_has_image(sock, seen=None):
    seen = seen if seen is not None else set()
    if not sock.is_linked: return False
    n = sock.links[0].from_node
    if n.name in seen: return False
    seen.add(n.name)
    if n.type == 'TEX_IMAGE': return True
    if n.type == 'GROUP': return True   # leave node groups to the exporter, which resolves what it can
    return any(_upstream_has_image(i, seen) for i in n.inputs if i.is_linked)


def _bsdf(mat):
    if not mat.use_nodes: return None
    out = [n for n in mat.node_tree.nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output] or [n for n in mat.node_tree.nodes if n.type == 'OUTPUT_MATERIAL']
    if out and out[0].inputs['Surface'].is_linked:
        n = out[0].inputs['Surface'].links[0].from_node
        if n.type == 'BSDF_PRINCIPLED': return n
    return next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)


def _surface_look(mat, bsdf):
    """Roughness / metal / glass cues from the material name, since the blend leaves every BSDF at its defaults."""
    nm = mat.name
    if GLASS_RE.search(nm) and not re.search(r"(frame|mullion|sash)", nm, re.I):
        bsdf.inputs["Roughness"].default_value = 0.05; bsdf.inputs["Metallic"].default_value = 0.0; _stats["glass"] += 1; return
    if bsdf.inputs["Roughness"].default_value == 0.5: bsdf.inputs["Roughness"].default_value = 0.45 if METAL_RE.search(nm) else (0.75 if ROOF_RE.search(nm) else 0.85)
    if METAL_RE.search(nm) and bsdf.inputs["Metallic"].default_value == 0.0: bsdf.inputs["Metallic"].default_value = 0.6


def _bake_material(mat, bsdf):
    """Bake mat's Base Color (procedural) on a TILE_M square at the origin; returns an image."""
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 1; sc.cycles.device = 'CPU'
    sc.render.bake.use_pass_direct = False; sc.render.bake.use_pass_indirect = False; sc.render.bake.use_pass_color = True; sc.render.bake.margin = 4
    me = bpy.data.meshes.new("astra_bake_tile")
    h = TILE_M
    me.from_pydata([(0, 0, 0), (h, 0, 0), (h, h, 0), (0, h, 0)], [], [(0, 1, 2, 3)]); me.update()
    uv = me.uv_layers.new(name="UVMap")
    for lp, (u, v) in zip(me.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): uv.data[lp.index].uv = (u, v)
    ob = bpy.data.objects.new("astra_bake_tile", me); sc.collection.objects.link(ob)
    me.materials.append(mat)
    img = bpy.data.images.new("bake_" + mat.name, BAKE_PX, BAKE_PX, alpha=False)
    node = mat.node_tree.nodes.new("ShaderNodeTexImage"); node.image = img
    mat.node_tree.nodes.active = node
    for o in bpy.context.view_layer.objects: o.select_set(False)
    ob.select_set(True); bpy.context.view_layer.objects.active = ob
    try: bpy.ops.object.bake(type='DIFFUSE', pass_filter={'COLOR'}, use_clear=True)
    finally:
        mat.node_tree.nodes.remove(node)
        bpy.data.objects.remove(ob); bpy.data.meshes.remove(me)
    return img


def _rebuild_textured(mat, bsdf, img):
    rough = bsdf.inputs["Roughness"].default_value
    nt = mat.node_tree; nt.nodes.clear()
    o = nt.nodes.new("ShaderNodeOutputMaterial"); p = nt.nodes.new("ShaderNodeBsdfPrincipled"); t = nt.nodes.new("ShaderNodeTexImage")
    t.image = img
    nt.links.new(t.outputs["Color"], p.inputs["Base Color"]); nt.links.new(p.outputs["BSDF"], o.inputs["Surface"])
    p.inputs["Roughness"].default_value = rough
    return p



# ---- CDA Resort overrides ----------------------------------------------------------------------------------------------------------
# Astra modelled the resort in "Neutral | ..." / "East wing | ..." greys (0.5-0.85). The real building (Coeur d'Alene Resort, seen from the lake) is
# warm cream / ivory with dark bronze-framed window bands, dark green-grey pitched roofs and copper-ish trim. Keyed by material base name.
# Colours are linear Base Color. tile = (metres across, metres up) of one generated texture repeat on the box UVs (pipeline metres, i.e. real).
FLOOR_M = 3.2
CREAM = (0.70, 0.58, 0.40)
RESORT_OV = [
    (r"^Neutral \| resort low wing", dict(tex="grid", col=CREAM, rough=0.8)),
    (r"^East wing \| warm ivory main masonry", dict(tex="grid", col=CREAM, rough=0.8)),
    (r"^Neutral \| south rooms body", dict(tex="grid", col=CREAM, rough=0.8)),
    (r"^Neutral \| clay", dict(tex="band", col=CREAM, rough=0.85)),
    (r"^East wing \| shaded ivory podium fascia", dict(tex="band", col=(0.62, 0.55, 0.43), rough=0.85)),
    (r"^Neutral \| roof", dict(col=(0.075, 0.095, 0.085), rough=0.7)),
    (r"^East wing \| roof membrane", dict(col=(0.075, 0.095, 0.085), rough=0.7)),
    (r"^Neutral \| copper roof", dict(col=(0.40, 0.20, 0.11), rough=0.4, metal=0.55)),
    (r"^East wing \| thin copper", dict(col=(0.40, 0.20, 0.11), rough=0.4, metal=0.55)),
    (r"^Neutral \| (recess|south room recess|south deep reveal|low reveals)", dict(col=(0.045, 0.04, 0.035), rough=0.9)),
    (r"^Neutral \| south balcony guard", dict(col=(0.30, 0.34, 0.33), rough=0.15)),
    (r"^NIC Shore \| zinc$", dict(col=(0.50, 0.52, 0.51), rough=0.45, metal=0.3)),   # NIC sheds: pale galvanized roofs (ortho, beach photos)
]
RESORT_OV = [(re.compile(a, re.I), b) for a, b in RESORT_OV]


def resort_override(name):
    base = re.sub(r"\.\d+$", "", name)
    for rx, spec in RESORT_OV:
        if rx.search(base): return spec
    return None


def _noise(rng, h, w, cells):
    """Smooth value noise in [0,1], tileable-ish, no scipy: bilinear upsample of a random grid."""
    g = rng.random((cells + 1, cells + 1)).astype(np.float32); g[-1] = g[0]; g[:, -1] = g[:, 0]
    ys = np.linspace(0, cells, h, endpoint=False); xs = np.linspace(0, cells, w, endpoint=False)
    y0 = ys.astype(int); x0 = xs.astype(int); fy = (ys - y0)[:, None]; fx = (xs - x0)[None, :]
    return (g[y0][:, x0] * (1 - fy) * (1 - fx) + g[y0 + 1][:, x0] * fy * (1 - fx) + g[y0][:, x0 + 1] * (1 - fy) * fx + g[y0 + 1][:, x0 + 1] * fy * fx)


def _srgb(c): return np.where(np.asarray(c) <= 0.0031308, np.asarray(c) * 12.92, 1.055 * np.power(np.maximum(c, 1e-6), 1 / 2.4) - 0.055)


def facade_pixels(kind, col, size=512):
    """RGBA float array (size x size, row 0 = bottom, V up): one bay 4 m wide x FLOOR_M high. Authored in sRGB (JPEG)."""
    rng = np.random.default_rng(7 if kind == "grid" else 11)
    v, u = np.mgrid[0:size, 0:size].astype(np.float32) / size   # v up
    base = _srgb(np.array(col, np.float32))
    wall = np.broadcast_to(base, (size, size, 3)).copy()
    n = 0.6 * _noise(rng, size, size, 8) + 0.4 * _noise(rng, size, size, 32)
    wall *= (0.93 + 0.12 * n)[..., None]
    streak = _noise(rng, size, size, 4)
    wall *= (1.0 - 0.10 * np.clip(_noise(rng, 1, size, 16)[0][None, :] * 1.6 - 0.6, 0, 1) * (1 - v))[..., None]   # vertical weathering streaks, heavier low
    wall[(v < 0.03) | (v > 0.985)] *= 0.68          # floor-line reveal at the repeat seam
    wall[(u < 0.008) | (u > 0.992)] *= 0.78          # panel joint
    if kind == "grid":
        win = (u > 0.13) & (u < 0.87) & (v > 0.26) & (v < 0.84)
        frame = ((u > 0.115) & (u < 0.885) & (v > 0.245) & (v < 0.855)) & ~win
        glass = np.stack([0.035 + 0.05 * v, 0.06 + 0.07 * v, 0.075 + 0.08 * v], -1) * (0.9 + 0.2 * streak)[..., None]
        wall[frame] = _srgb(np.array([0.07, 0.065, 0.05], np.float32))
        wall[win] = glass[win]
        mull = win & (np.abs(u - 0.5) < 0.012); wall[mull] = _srgb(np.array([0.07, 0.065, 0.05], np.float32))
        tran = win & (np.abs(v - 0.62) < 0.008); wall[tran] = _srgb(np.array([0.07, 0.065, 0.05], np.float32))
        sill = (v > 0.215) & (v <= 0.245) & (u > 0.10) & (u < 0.90); wall[sill] *= 0.72
    out = np.ones((size, size, 4), np.float32); out[..., :3] = np.clip(wall, 0, 1)
    return out


def apply_resort_override(mat, spec):
    """Rebuild mat (a local copy) per spec. Returns ("tex"|"flat", tile)."""
    nt = mat.node_tree; nt.nodes.clear()
    o = nt.nodes.new("ShaderNodeOutputMaterial"); p = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(p.outputs["BSDF"], o.inputs["Surface"])
    p.inputs["Base Color"].default_value = (*spec["col"], 1.0)
    p.inputs["Roughness"].default_value = spec.get("rough", 0.8); p.inputs["Metallic"].default_value = spec.get("metal", 0.0)
    if "tex" not in spec: return "flat", None
    import os, tempfile
    key = "resort_" + spec["tex"] + "_" + "_".join("%03d" % int(c * 255) for c in spec["col"])
    img = bpy.data.images.get(key)
    if img is None:
        img = bpy.data.images.new(key, 512, 512, alpha=False)
        img.pixels.foreach_set(facade_pixels(spec["tex"], spec["col"]).ravel())
        tdir = os.path.join(tempfile.gettempdir(), "astra_bake"); os.makedirs(tdir, exist_ok=True)
        img.file_format = 'JPEG'; img.filepath_raw = os.path.join(tdir, key + ".jpg")
        bpy.context.scene.render.image_settings.file_format = 'JPEG'; bpy.context.scene.render.image_settings.quality = 90
        img.save(); img.reload()
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img
    nt.links.new(t.outputs["Color"], p.inputs["Base Color"])
    return "tex", (4.0, FLOOR_M)


_nomat = {}


def nomat_material(obj_name, kind):
    """Astra's resort massing (J1/J2 returns, A upper core, A2 gables, B foundations, NW ramp/landing ...) has no material at all and exported
    as plain white. Pick a sensible one from the object name."""
    n = obj_name.lower()
    if re.search(r"gable|roof|dormer", n): key, spec = "roof", dict(col=(0.075, 0.095, 0.085), rough=0.7)
    elif re.search(r"rail|silhouette", n): key, spec = "rail", dict(col=(0.06, 0.06, 0.055), rough=0.5, metal=0.4)
    elif re.search(r"ramp|landing|walking|cap|apron|terrace|foundation|grade|base|plinth|footing|abutment", n) or kind in ("ground", "dock"):
        key, spec = "conc", dict(col=(0.34, 0.33, 0.30), rough=0.9)
    else: key, spec = "wall", dict(tex="band", col=CREAM, rough=0.85)
    if key not in _nomat:
        m = bpy.data.materials.new("astra_nomat_" + key); m.use_nodes = True
        res, tile = apply_resort_override(m, spec)
        if tile: _tile[m.name] = tile
        _nomat[key] = (m, res)
    return _nomat[key]


def fix_material(mat):
    """Make mat exportable with its intended look. Returns "tex" if faces need the box UVs, else "flat"/"ok"."""
    if mat is None: return mat, "ok"
    key = (mat.name, mat.library.filepath if mat.library else "")
    if key in _fixed: return _fixed[key]
    orig = mat
    if mat.library or mat.users > 1:   # Astra's materials come from packed linked libraries: edits to linked data are discarded, so work on a local copy
        nm = mat.name; mat = mat.copy()
        try: mat.name = nm
        except Exception: pass
    res = "ok"
    spec = resort_override(orig.name)
    if spec:
        res, tile = apply_resort_override(mat, spec)
        if tile: _tile[mat.name] = tile
        _stats["resort"] = _stats.get("resort", 0) + 1
        _fixed[key] = (mat, res); return mat, res
    bsdf = _bsdf(mat)
    if bsdf is not None:
        bc = bsdf.inputs["Base Color"]
        if not bc.is_linked:
            cur = tuple(bc.default_value)[:3]
            if all(abs(x - 0.8) < 1e-3 for x in cur):    # case A: intended colour is the viewport colour
                dc = tuple(mat.diffuse_color)
                bc.default_value = (dc[0], dc[1], dc[2], 1.0)
                res = "flat"
            _surface_look(mat, bsdf)
        elif not _upstream_has_image(bc):    # case B: procedural
            try:
                img = _bake_material(mat, bsdf)
                px = np.empty(BAKE_PX * BAKE_PX * 4, np.float32); img.pixels.foreach_get(px)
                avg = px.reshape(-1, 4)[:, :3].mean(0)
                import os, tempfile
                tdir = os.path.join(tempfile.gettempdir(), "astra_bake"); os.makedirs(tdir, exist_ok=True)
                img.file_format = 'JPEG'; img.filepath_raw = os.path.join(tdir, re.sub(r"[^A-Za-z0-9]+", "_", mat.name) + ".jpg")
                scn = bpy.context.scene; scn.render.image_settings.file_format = 'JPEG'; scn.render.image_settings.quality = 88
                img.save(); img.reload()
                bsdf2 = _rebuild_textured(mat, bsdf, img)
                mat["astra_avg"] = [float(x) for x in avg]
                _surface_look(mat, bsdf2)
                res = "tex"
            except Exception as e:
                print("ASTRA bake failed", mat.name, e)
                dc = tuple(mat.diffuse_color); bc.default_value = (dc[0], dc[1], dc[2], 1.0); res = "flat"
        else: res = "ok"
    _stats[res if res in _stats else "ok"] += 1
    _fixed[key] = (mat, res)
    return mat, res


def box_uv(me, wm_world_verts, wm3, tex_slots):
    """Write box-projected UVs (world metres / TILE_M) for the faces whose material slot is in tex_slots."""
    uvl = me.uv_layers[0] if len(me.uv_layers) else me.uv_layers.new(name="UVMap")   # the exporter's TEXCOORD_0 is the first layer
    nl = len(me.loops)
    lv = np.empty(nl, np.int32); me.loops.foreach_get("vertex_index", lv)
    uv = np.empty(nl * 2, np.float32); uvl.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
    npoly = len(me.polygons)
    mi = np.empty(npoly, np.int32); me.polygons.foreach_get("material_index", mi)
    ls = np.empty(npoly, np.int32); me.polygons.foreach_get("loop_start", ls)
    lt = np.empty(npoly, np.int32); me.polygons.foreach_get("loop_total", lt)
    nrm = np.empty(npoly * 3, np.float32); me.polygons.foreach_get("normal", nrm); nrm = nrm.reshape(-1, 3) @ wm3.T
    poly_of_loop = np.repeat(np.arange(npoly), lt)
    slot_of_loop = mi[poly_of_loop]
    sel = np.isin(slot_of_loop, list(tex_slots))
    tu = np.full(nl, TILE_M, np.float32); tv = np.full(nl, TILE_M, np.float32)
    for sl, (a_, b_) in tex_slots.items(): m_ = slot_of_loop == sl; tu[m_] = a_; tv[m_] = b_
    P = wm_world_verts[lv]
    an = np.abs(nrm[poly_of_loop])
    ax = an.argmax(1)
    u = np.where(ax == 0, P[:, 1], P[:, 0]); v = np.where(ax == 2, P[:, 1], P[:, 2])
    uv[sel] = (np.c_[u / tu, v / tv])[sel]
    uvl.data.foreach_set("uv", uv.ravel())


seen = {}
tree_locs = []   # pipeline (E, N) of every authored tree, to drop the scatter points they replace
for inst in dg.object_instances:
    ob = inst.object
    if ob.type != 'MESH': continue
    owner = inst.parent.original if (inst.is_instance and inst.parent) else ob.original
    if owner.name.startswith(SKIP_PREFIX) or owner.name in SKIP_EXACT: continue
    if owner.hide_render or owner.hide_viewport or ob.hide_render: continue
    if ob.original.name.startswith(SKIP_PREFIX): continue
    coll = owner.instance_collection.name if owner.instance_collection else ""
    kind = kind_of(owner.name, coll)
    me = bpy.data.meshes.new_from_object(ob, preserve_all_data_layers=True, depsgraph=dg)
    if len(me.polygons) == 0: bpy.data.meshes.remove(me); continue
    flatten_big_textures(me)
    wm = inst.matrix_world.copy()
    if ob.original.name == "NIC Sunspot Support Shed":   # NIC Outdoor Pursuits shed: photos + ortho show red walls under a pale galvanized roof
        names = [m.name if m else "" for m in me.materials]
        if "NIC Shore | shed_red" in names and "NIC Shore | zinc" in names:
            ir, iz = names.index("NIC Shore | shed_red"), names.index("NIC Shore | zinc"); m3 = wm.to_3x3()
            for pg in me.polygons:
                if pg.material_index == ir and (m3 @ pg.normal).normalized().z > 0.4: pg.material_index = iz
    v = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", v); v = v.reshape(-1, 3)
    w = (np.c_[v, np.ones(len(v))] @ np.array(wm).T)[:, :3]
    if kind != "tree":
        tex_slots = {}
        if not any(me.materials):
            nm0, res0 = nomat_material(ob.name + " " + owner.name, kind)
            me.materials.clear(); me.materials.append(nm0)
            _stats["nomat"] = _stats.get("nomat", 0) + 1
            mi0 = np.zeros(len(me.polygons), np.int32); me.polygons.foreach_set("material_index", mi0)
            if res0 == "tex": tex_slots[0] = _tile.get(nm0.name, (TILE_M, TILE_M))
        else:
            for i, m in enumerate(list(me.materials)):
                nm_, res_ = fix_material(m)
                if nm_ is not m: me.materials[i] = nm_
                if res_ == "tex": tex_slots[i] = _tile.get(nm_.name, (TILE_M, TILE_M))
        if tex_slots: box_uv(me, w, np.array(wm.to_3x3()), tex_slots)
    if kind == "tree" and len(me.polygons) >= 600:
        deciduous = bool(re.search(r"deciduous|broadleaf", owner.name + coll, re.I))
        key = (re.sub(r"\.\d+$", "", ob.data.name), len(me.polygons), deciduous)
        seen.setdefault(key, []).append((wm, me.copy()))
    me.transform(TO_UNITY_BLENDER @ wm)
    if kind == "ground": me.transform(Matrix.Translation((0, 0, GROUND_LIFT)))   # Astra's slabs sit within ~0.3 m of the 2.2 m terrain mesh: lift them clear (Unity Y) so terrain stops z-fighting / poking through
    new = bpy.data.objects.new(ob.name, me); stage.objects.link(new)
    group = "trees" if kind == "tree" else "structures"
    objs[group].append(new); n_inst += 1
    xy = np.array([web(E, N) for E, N in w[:, :2]])
    if kind == "tree":
        c0 = w[:, :2].mean(0); tree_locs.append((float(c0[0]), float(c0[1]), float(w[:, 2].max() - w[:, 2].min())))
    elif len(xy) >= 3:
        h = hull2d(xy)
        if len(h) >= 3:
            hulls.append({"name": owner.name, "kind": kind, "hull": [round(float(v), 2) for xz in h for v in xz], "z0": round(float(w[:, 2].min()), 1), "z1": round(float(w[:, 2].max()), 1)})
print("ASTRA materials", _stats)
print("ASTRA instances", n_inst, {k: len(v) for k, v in objs.items()}, "hulls", len(hulls))


def export(objlist, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objlist: o.select_set(True)
    bpy.context.view_layer.objects.active = objlist[0]
    path = OUT + "/" + name
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True, export_apply=False,
                              export_materials='EXPORT', export_image_format='AUTO', export_cameras=False, export_lights=False,
                              export_animations=False, export_extras=False, export_texcoords=True, export_normals=True)
    print("ASTRA wrote", path)


export(objs["structures"], "cda-astra-structures.glb")
if objs["trees"]: export(objs["trees"], "cda-astra-trees.glb")

# ---- scatter points -------------------------------------------------------------------------------------------------------------
t = bpy.data.objects["Trees"].data
n = len(t.vertices)
P = np.empty(n * 3, np.float32); t.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
sc = np.empty(n, np.float32); t.attributes["scale"].data.foreach_get("value", sc)
rt = np.empty(n, np.float32); t.attributes["rot"].data.foreach_get("value", rt)
vr = np.empty(n, np.int32); t.attributes["variant"].data.foreach_get("value", vr)
keep = np.ones(n, bool)
for E, N, hh in tree_locs:   # an authored tree replaces the scatter point under it (its own source point, or any within 3 m)
    keep &= (P[:, 0] - E) ** 2 + (P[:, 1] - N) ** 2 > 3.0 ** 2
wx = a * P[:, 0] + b * P[:, 1] + tx; wz = c * P[:, 0] + d * P[:, 1] + tz
with open(OUT + "/cda-astra-scatter.bytes", "wb") as f:
    k = int(keep.sum())
    f.write(b"FLAT"); f.write(struct.pack("<II", 1, k))
    rec = np.zeros(k, dtype=[("x", "<f4"), ("z", "<f4"), ("h", "<f4"), ("rot", "<f4"), ("var", "<u4")])
    rec["x"] = wx[keep]; rec["z"] = wz[keep]; rec["h"] = sc[keep]; rec["rot"] = rt[keep]; rec["var"] = vr[keep]
    f.write(rec.tobytes())
print("ASTRA scatter", int(keep.sum()), "of", n, "variants", np.bincount(vr[keep]).tolist(), "height m", float(sc.min()), float(np.median(sc)), float(sc.max()))

# ---- prototypes: unique authored tree meshes, unit height, trunk base at the origin, a full and a decimated level -------------------
protos = []
pstage = []
for i, (key, lst) in enumerate(sorted(seen.items(), key=lambda kv: (kv[0][2], -len(kv[1])))):
    if len([p for p in protos if p["deciduous"] == key[2]]) >= (3 if key[2] else 8): continue
    print('ASTRA proto candidate', key, len(lst))
    wm, me = lst[0]
    me = me.copy(); me.transform(wm)
    v = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", v); v = v.reshape(-1, 3)
    lo = v.min(0); hi = v.max(0); height = float(hi[2] - lo[2])
    if height < 3: bpy.data.meshes.remove(me); continue
    base = Matrix.Translation((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2]))
    me.transform(Matrix.Scale(1.0 / height, 4) @ base)
    pid = "astra_%s_%d" % ("broadleaf" if key[2] else "conifer", len(protos))
    for lod, ratio in ((0, 1.0), (1, 0.14)):
        m2 = me.copy()
        o2 = bpy.data.objects.new("%s_lod%d" % (pid, lod), m2); stage.objects.link(o2)
        if ratio < 1:
            bpy.context.view_layer.objects.active = o2
            md = o2.modifiers.new("dec", 'DECIMATE'); md.ratio = ratio
        pstage.append(o2)
    protos.append({"id": pid, "height": round(height, 2), "deciduous": key[2], "tris": len(me.polygons), "source": key[0], "uses": len(lst)})
if pstage:
    # apply the decimate modifiers through the evaluated depsgraph
    dg2 = bpy.context.evaluated_depsgraph_get()
    for o in pstage:
        if o.modifiers:
            em = bpy.data.meshes.new_from_object(o.evaluated_get(dg2)); o.modifiers.clear(); o.data = em
    export(pstage, "cda-astra-protos.glb")
print("ASTRA protos", protos)

man = {"version": 1, "affine": AFF, "hulls": hulls, "protos": protos, "scatter": int(keep.sum()), "authoredTrees": len(objs["trees"]),
       "structures": [o.name for o in objs["structures"]][:2000]}
json.dump(man, open(OUT + "/cda-astra.json", "w"))
print("ASTRA done")
