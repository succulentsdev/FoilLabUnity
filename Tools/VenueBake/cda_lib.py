# cda_lib.py: shared Blender helpers for the Coeur d'Alene landmark assets (blender_cda_resort.py, blender_cda_marina.py).
# Geometry is collected as flat polygons per surface group ("<piece>.<surface>" or just "<surface>"), then built into real Blender objects
# with UVs and textured Principled materials (procedural textures generated here with numpy, packed into the file), saved as a .blend and
# exported as a .glb that Editor/VenuePropImporter turns into the game's prop library meshes / materials.
import bpy, math, os
import numpy as np
from mathutils import Vector

groups = {}   # name -> (verts [(x, y, z, nx, ny, nz, u, v)], tri indices)

# surface -> (uv tile size u, v in metres, v origin z, texture builder name, base colour sRGB, roughness, metallic)
SURF = {
    "stucco": (4.0, 4.0, 0.0, "stucco", (0.86, 0.80, 0.68), 0.85, 0.0),
    "facade": (3.4, 3.05, 5.0, "window", (1, 1, 1), 0.35, 0.0),
    "trim": (3.0, 3.0, 0.0, "plain", (0.86, 0.85, 0.82), 0.7, 0.0),
    "roof": (2.0, 2.0, 0.0, "tiles", (1, 1, 1), 0.55, 0.0),
    "dark": (2.0, 2.0, 0.0, None, (0.02, 0.025, 0.03), 0.08, 0.0),
    "canvas": (1.0, 1.0, 0.0, "weave_blue", (1, 1, 1), 0.8, 0.0),
    "under": (1.0, 1.0, 0.0, "weave_dark", (1, 1, 1), 0.9, 0.0),
    "frame": (2.0, 2.0, 0.0, None, (0.62, 0.63, 0.64), 0.4, 0.85),
    "hull": (4.0, 4.0, 0.0, "plain", (0.88, 0.88, 0.86), 0.3, 0.0),
    "white": (4.0, 4.0, 0.0, "plain", (0.88, 0.88, 0.86), 0.5, 0.0),
    "stripe": (4.0, 4.0, 0.0, None, (0.015, 0.03, 0.12), 0.35, 0.0),
    "canopy": (2.0, 2.0, 0.0, "weave_dark", (1, 1, 1), 0.85, 0.0),
    "deck": (2.0, 2.0, 0.0, "plain", (0.38, 0.30, 0.22), 0.8, 0.0),
}

def poly(g, pts, away=None, n=None):
    """Flat polygon, fan-triangulated; normal from the winding (Newell), turned to face away from `away` when given."""
    p = [Vector(x) for x in pts]
    if n is None:
        n = Vector((0, 0, 0))
        for i in range(len(p)):
            a, b = p[i], p[(i + 1) % len(p)]
            n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
        if n.length < 1e-9: return
        n.normalize()
        if away is not None:
            c = sum(p, Vector()) / len(p)
            if n.dot(c - Vector(away)) < 0: p.reverse(); n = -n
    surf = g.split(".")[-1]; tu, tv, v0, *_ = SURF[surf]
    if abs(n.z) > 0.985: t = Vector((1, 0, 0)); b = Vector((0, 1, 0))
    else:
        t = Vector((-n.y, n.x, 0)).normalized(); b = n.cross(t).normalized()
        if b.z < 0: b = -b; t = -t
    V, I = groups.setdefault(g, ([], [])); base = len(V)
    for q in p:
        if abs(n.z) > 0.985: u, v = q.x / tu, q.y / tv
        else: u, v = q.dot(t) / tu, (q.dot(b) - (v0 * b.z)) / tv
        V.append((q.x, q.y, q.z, n.x, n.y, n.z, u, v))
    for i in range(1, len(p) - 1): I += [base, base + i, base + i + 1]

def box(g, x0, x1, y0, y1, z0, z1, top=True, bottom=False):
    c = ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
    poly(g, [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], c)
    poly(g, [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], c)
    poly(g, [(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)], c)
    poly(g, [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], c)
    if top: poly(g, [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], c)
    if bottom: poly(g, [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], c)

# ---- procedural textures (sRGB, tileable) ---------------------------------------------------------------------------------------------------
def _noise(n, seed, amp):
    r = np.random.RandomState(seed); return 1.0 + (r.rand(n, n) - 0.5) * 2 * amp

def tex_pixels(kind, n=512):
    """RGBA float array (n, n, 4), row 0 = bottom (Blender / glTF v up after the exporter's flip)."""
    img = np.ones((n, n, 4), dtype=np.float32)
    y, x = np.mgrid[0:n, 0:n]; fy, fx = y / n, x / n
    if kind == "stucco":
        c = np.array([0.86, 0.80, 0.68]); k = _noise(n, 1, 0.035) * (1 + 0.025 * np.sin(fy * 2 * math.pi * 6))
        img[..., :3] = c * k[..., None]
        line = (np.abs(fy - 0.5) < 0.004) | (fy < 0.003)   # a score line every tile
        img[line, :3] *= 0.82
    elif kind == "window":
        # one storey (v 0..1) x one 3.4 m bay (u 0..1): cream spandrel below, a recessed glazed window above, white frame + mullion
        sp = np.array([0.86, 0.80, 0.68]) * _noise(n, 2, 0.03)[..., None]
        img[..., :3] = sp
        wx0, wx1, wy0, wy1 = 0.10, 0.90, 0.40, 0.90
        inw = (fx > wx0) & (fx < wx1) & (fy > wy0) & (fy < wy1)
        glass = np.array([0.030, 0.050, 0.075]) + (fy[..., None] - 0.4) * np.array([0.05, 0.07, 0.10])   # sky reflection gradient
        img[inw, :3] = glass[inw]
        fr = 0.025
        frame = inw & ((fx < wx0 + fr) | (fx > wx1 - fr) | (fy < wy0 + fr) | (fy > wy1 - fr) | (np.abs(fx - 0.5) < 0.012) | (np.abs(fy - 0.65) < 0.010))
        img[frame, :3] = (0.88, 0.87, 0.84)
        sill = (fx > wx0 - 0.03) & (fx < wx1 + 0.03) & (fy > wy0 - 0.045) & (fy <= wy0)
        img[sill, :3] = (0.70, 0.64, 0.50)
        sh = inw & ~frame & ((fx < wx0 + fr + 0.025) | (fy > wy1 - fr - 0.04)); img[sh, :3] *= 0.6   # reveal shadow
    elif kind == "tiles":
        rows = 8; r = (fy * rows) % 1.0; ri = (fy * rows).astype(int)
        col = (fx * 6 + (ri % 2) * 0.5) % 1.0
        base = np.array([0.72, 0.30, 0.15]) * _noise(n, 3, 0.10)[..., None]
        shade = 0.62 + 0.38 * np.clip(r * 1.7, 0, 1)            # each course is lighter at its lower, exposed edge
        img[..., :3] = base * shade[..., None]
        img[(col < 0.04) | (col > 0.96), :3] *= 0.7
        img[r < 0.06, :3] *= 0.55
    elif kind.startswith("weave"):
        c = np.array([0.03, 0.22, 0.65]) if kind == "weave_blue" else np.array([0.01, 0.04, 0.14])
        w = 0.93 + 0.07 * (np.sin(fx * 2 * math.pi * 64) * np.sin(fy * 2 * math.pi * 64))
        img[..., :3] = c * (w * _noise(n, 4, 0.04))[..., None]
    else:
        img[..., :3] = 1.0
        img[..., :3] *= _noise(n, 5, 0.02)[..., None]
    return np.clip(img, 0, 1)

_mats = {}
def material(surf):
    if surf in _mats: return _mats[surf]
    tu, tv, v0, tex, col, rough, metal = SURF[surf]
    m = bpy.data.materials.new("cda_" + surf); m.use_nodes = True; bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = rough; bsdf.inputs["Metallic"].default_value = metal
    srgb = tuple(col) + (1,)
    if tex:
        im = bpy.data.images.new("cda_" + surf + "_" + tex, 512, 512, alpha=False)
        px = tex_pixels(tex)
        tint = np.array(col + (1,), dtype=np.float32)
        px = px * tint if tex in ("plain", "stucco") and col != (1, 1, 1) and tex == "plain" else px
        im.pixels.foreach_set(px.ravel()); im.pack()
        node = m.node_tree.nodes.new("ShaderNodeTexImage"); node.image = im
        m.node_tree.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        # base colour factor is linear in Blender: convert from the sRGB colour above
        lin = tuple((c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4) for c in col) + (1,)
        bsdf.inputs["Base Color"].default_value = lin
    _mats[surf] = m
    return m

def build(piece=None, shift=(0, 0, 0), rot90=False):
    """Blender objects for every group of `piece` (None = all, groups without a dot): vertices shifted, optionally turned 90 degrees about z
    ((x, y) -> (-y, x)); returns the objects."""
    objs = []
    for name, (V, I) in groups.items():
        if piece is not None and not name.startswith(piece + "."): continue
        surf = name.split(".")[-1]
        me = bpy.data.meshes.new(name); verts, faces, uvs, nrm = [], [], [], []
        for (x, y, z, nx, ny, nz, u, v) in V:
            x, y, z = x + shift[0], y + shift[1], z + shift[2]
            if rot90: x, y, nx, ny = -y, x, -ny, nx
            verts.append((x, y, z)); nrm.append((nx, ny, nz)); uvs.append((u, v))
        faces = [tuple(I[i:i + 3]) for i in range(0, len(I), 3)]
        me.from_pydata(verts, [], faces); me.update()
        uv = me.uv_layers.new(name="UVMap")
        for li, loop in enumerate(me.loops): uv.data[li].uv = uvs[loop.vertex_index]
        me.materials.append(material(surf))
        ob = bpy.data.objects.new(name.replace(".", "_"), me); bpy.context.scene.collection.objects.link(ob)
        for poly_ in me.polygons: poly_.use_smooth = True
        objs.append(ob)
    return objs

def export(objs, glb_path, blend_path=None):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    os.makedirs(os.path.dirname(os.path.abspath(glb_path)), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=glb_path, export_format="GLB", use_selection=True, export_apply=True, export_yup=True,
                              export_image_format="AUTO", export_materials="EXPORT", export_normals=True, export_texcoords=True)
    if blend_path: bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(blend_path))
    print("EXPORT", glb_path, sum(len(o.data.polygons) for o in objs), "tris")

def preview(out_dir, views, extra=None, dist_scale=1.0):
    """Render the built scene (water plane, sun, sky) from views [(name, cam_pos, aim, lens)]."""
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=3000, location=(0, 0, 0)); w = bpy.context.object
    wm = bpy.data.materials.new("water"); wm.use_nodes = True; b = wm.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.01, 0.04, 0.09, 1); b.inputs["Roughness"].default_value = 0.08; w.data.materials.append(wm)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sun.data.energy = 5.5; sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    wd = bpy.data.worlds.new("w"); sc.world = wd; wd.use_nodes = True
    wd.node_tree.nodes["Background"].inputs[0].default_value = (0.42, 0.58, 0.85, 1); wd.node_tree.nodes["Background"].inputs[1].default_value = 0.5
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "CYCLES"
    sc.view_settings.view_transform = "AgX"; sc.render.resolution_x, sc.render.resolution_y = 1000, 700
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.clip_end = 5000
    for name, pos, aim, lens in views:
        cam.location = pos; cam.rotation_euler = (Vector(aim) - Vector(pos)).to_track_quat("-Z", "Y").to_euler(); cam.data.lens = lens
        sc.render.filepath = os.path.join(out_dir, name + ".png"); bpy.ops.render.render(write_still=True)
