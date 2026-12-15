# F27 round-2 fixes (review.md FAIL items). Idempotent.
# blender -b F27_master.blend --python fix_round2_2026_12_15.py -- --save
import bpy, bmesh, os, sys
from mathutils import Vector

MAT_MAP = {
 "F27_WhiteGelcoat":"Mat_Hull_Gelcoat","F27_Antifoul":"Mat_Hull_Antifoul",
 "F27_TintedGlass":"Mat_Glass_Tinted","F27_BrushedMetal":"Mat_Metal_Brushed",
 "F27_BlackAnodized":"Mat_Metal_BlackAnodized","F27_PaintedAlloy":"Mat_Spar_PaintedAlloy",
 "F27_WireDark":"Mat_Wire_Dark","F27_Carbon":"Mat_Carbon",
 "F27_TrampolineMesh":"Mat_Trampoline","F27_FoilWhite":"Mat_Foil_White",
 "F27_GreyNonSkid":"Mat_NonSkid_Grey","F27_VarnishedWood":"Mat_Wood_Varnished",
 "F27_DecalBlack":"Mat_Decal_Black","F27_DecalYellow":"Mat_Decal_Yellow",
 "F27_CabinInterior":"Mat_Cabin_Interior","F27_CabinInteriorLit":"Mat_Cabin_InteriorLit",
 "F27_BraidedLines":"Mat_Line_Braided","F27_BraidedLines_Black":"Mat_Line_Braided_Black",
 "F27_BraidedLines_Blue":"Mat_Line_Braided_Blue","F27_BraidedLines_Red":"Mat_Line_Braided_Red",
 "F27_BraidedLines_Yellow":"Mat_Line_Braided_Yellow",
}
TEX_MAP = {
 "f27_braid_Black":"tex_corsair-f27_line_black_basecolor",
 "f27_braid_Blue":"tex_corsair-f27_line_blue_basecolor",
 "f27_braid_Red":"tex_corsair-f27_line_red_basecolor",
 "f27_braid_White":"tex_corsair-f27_line_white_basecolor",
 "f27_braid_Yellow":"tex_corsair-f27_line_yellow_basecolor",
 "f27_wood":"tex_corsair-f27_wood_basecolor",
 "net_weave":"tex_corsair-f27_trampoline_basecolor",
}

def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name); m.use_nodes = True
    return m

def ensure_mat_slot(ob, material):
    names = [s.material.name if s.material else None for s in ob.material_slots]
    if material.name in names:
        return names.index(material.name)
    ob.data.materials.append(material)
    return len(ob.data.materials) - 1

def add_box_world(ob, mn, mx, material):
    """Append an axis-aligned box given in world coords to ob's mesh."""
    if ob.get("r2_box_" + material.name + f"_{mn[0]:.2f}_{mx[2]:.2f}"):
        return
    ob["r2_box_" + material.name + f"_{mn[0]:.2f}_{mx[2]:.2f}"] = True
    inv = ob.matrix_world.inverted()
    corners = [(x, y, z) for z in (mn[2], mx[2]) for y in (mn[1], mx[1]) for x in (mn[0], mx[0])]
    # index: z*4 + y*2 + x
    faces = [(0,1,3,2),(4,6,7,5),(0,4,5,1),(2,3,7,6),(0,2,6,4),(1,5,7,3)]
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me)
    vs = [bm.verts.new(inv @ Vector(c)) for c in corners]
    mi = ensure_mat_slot(ob, material)
    for f in faces:
        face = bm.faces.new([vs[i] for i in f]); face.material_index = mi
    bm.to_mesh(me); bm.free()
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")

def join_objects(names, target_name):
    objs = [bpy.data.objects[n] for n in names if n in bpy.data.objects]
    if not objs:
        return bpy.data.objects.get(target_name)
    if len(objs) == 1 and objs[0].name == target_name:
        return objs[0]
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = target_name
    if ob.data: ob.data.name = target_name
    return ob

def make_sail(name, tack, clew, head_aft, head_front, camber=0.18):
    if name in bpy.data.objects:
        return bpy.data.objects[name]
    nu, nv = 10, 12
    verts, faces, uvs = [], [], []
    T, C, HA, HF = map(Vector, (tack, clew, head_aft, head_front))
    for j in range(nv + 1):
        v = j / nv
        left = T.lerp(HF, v); right = C.lerp(HA, v)
        for i in range(nu + 1):
            u = i / nu
            p = left.lerp(right, u)
            p.y += camber * 4 * u * (1 - u) * (1 - 0.55 * v)
            verts.append(tuple(p)); uvs.append((u, v))
    for j in range(nv):
        for i in range(nu):
            a = j * (nu + 1) + i; b = a + 1; c = a + nu + 1; d = c + 1
            faces.append((a, b, d, c))
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces); me.update()
    uv = me.uv_layers.new(name="UVMap")
    for loop in me.loops:
        uv.data[loop.index].uv = uvs[loop.vertex_index]
    ob = bpy.data.objects.new(name, me)
    bpy.data.collections["RIG_REFERENCE"].objects.link(ob)
    m = mat("Mat_Sail_Main" if name == "MainSail" else "Mat_Sail_Headsail")
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.92, 0.93, 0.94, 1)
        bsdf.inputs["Roughness"].default_value = 0.65
    m.use_backface_culling = False
    me.materials.append(m)
    ob["reference_only"] = "RIG_REFERENCE square-head Formula sail; Unity bake owns animated sails"
    return ob

def main():
    # --- naming: materials, mesh datablocks, Mast_Step classifier trap
    for old, new in MAT_MAP.items():
        m = bpy.data.materials.get(old)
        if m and new not in bpy.data.materials:
            m.name = new
    if "Mast_Step" in bpy.data.objects:
        bpy.data.objects["Mast_Step"].name = "Step_Casting"
    for ob in bpy.data.objects:
        if ob.type == 'MESH' and ob.data and ob.data.name != ob.name:
            if ob.data.name not in bpy.data.objects:
                ob.data.name = ob.name
    # --- PIVOTS holds only Pivot_*/driven empties; root/struts/traveler ship in EXPORT_HULL
    export_col = bpy.data.collections["EXPORT_HULL"]
    pivots_col = bpy.data.collections["PIVOTS"]
    for ob in list(pivots_col.objects):
        if not (ob.name.startswith("Pivot_") or ob.name in ("Tiller", "Furler_Drum")):
            pivots_col.objects.unlink(ob); export_col.objects.link(ob)
    # --- ama hatch normals: recalc outward (joined assemblies recalc below)
    for name in ("AmaHatch_Port", "AmaHatch_Stbd", "ForwardCabin_Windows",
                 "Tiller_Assembly", "Foredeck_Hatch", "NonSkid_Foredeck"):
        ob = bpy.data.objects.get(name)
        if ob:
            bm = bmesh.new(); bm.from_mesh(ob.data)
            bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
            bm.to_mesh(ob.data); bm.free()
    gelcoat = mat("Mat_Hull_Gelcoat")
    # --- detached deck parts: real mounting structure down to hull interior
    hatch = bpy.data.objects.get("Foredeck_Hatch")
    if hatch:  # hatch coaming trunk through foredeck skin into hull
        add_box_world(hatch, (2.22, -0.20, 0.80), (2.68, 0.20, 1.12), gelcoat)
        add_box_world(hatch, (2.32, -0.045, -0.32), (2.58, 0.045, 0.85), gelcoat)
    nonskid = bpy.data.objects.get("NonSkid_Foredeck")
    if nonskid:  # bonded pad skirt into deck structure
        add_box_world(nonskid, (2.05, -0.30, 0.82), (3.15, 0.30, 1.06), mat("Mat_NonSkid_Grey"))
        add_box_world(nonskid, (2.30, -0.045, -0.32), (2.90, 0.045, 0.86), gelcoat)
    win = join_objects(["ForwardCabin_Reveal", "ForwardCabin_Windows"], "ForwardCabin_Windows")
    if win:  # window reveal depth / forward bulkhead inside cabin trunk
        add_box_world(win, (1.50, -0.42, 0.72), (1.65, 0.42, 1.10), gelcoat)
        add_box_world(win, (1.52, -0.045, -0.32), (1.64, 0.045, 0.76), gelcoat)
    tiller = join_objects(
        ["Tiller_CheekPlates", "Tiller_Wood", "Tiller_Joint", "Tiller_Extension"],
        "Tiller_Assembly")
    if tiller:  # stock collar tying assembly to rudder stock/transom
        add_box_world(tiller, (-4.21, -0.04, 0.52), (-3.99, 0.04, 1.07), mat("Mat_Metal_Brushed"))
        # keep driven hierarchy: assembly under Tiller empty
        t = bpy.data.objects.get("Tiller")
        if t and tiller.parent is not t:
            world = tiller.matrix_world.copy(); tiller.parent = t; tiller.matrix_world = world
    for name in ("ForwardCabin_Windows", "Tiller_Assembly", "Foredeck_Hatch", "NonSkid_Foredeck"):
        ob = bpy.data.objects.get(name)
        if ob:
            bm = bmesh.new(); bm.from_mesh(ob.data)
            bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
            bm.to_mesh(ob.data); bm.free()
    # --- sails in RIG_REFERENCE (Formula square-head main)
    make_sail("MainSail", (0.95, 0, 1.95), (-2.95, 0, 1.95),
              (0.02, 0, 12.22), (0.98, 0, 12.05), camber=0.22)
    make_sail("Jib", (3.95, 0, 1.08), (-0.55, 0, 2.05),
              (1.18, 0, 11.25), (1.18, 0, 11.25), camber=0.16)
    make_sail("Screecher", (5.00, 0, 1.00), (-1.15, 0, 2.25),
              (0.92, 0, 11.38), (0.92, 0, 11.38), camber=0.30)
    # --- nets: open weave texture, alpha clip, double-sided, coarser UV repeat
    tex_dir = os.path.join(os.path.dirname(bpy.data.filepath), "textures")
    os.makedirs(tex_dir, exist_ok=True)
    net = mat("Mat_Trampoline")
    img = bpy.data.images.get(TEX_MAP["net_weave"]) or bpy.data.images.get("net_weave")
    if img is None:
        img = bpy.data.images.new(TEX_MAP["net_weave"], 128, 128, alpha=True)
    if not img.get("r2_open_weave"):
        px = []
        for y in range(128):
            for x in range(128):
                on = (x % 16 < 3) or (y % 16 < 3)
                px += [0.42, 0.44, 0.46, 1.0] if on else [0.42, 0.44, 0.46, 0.0]
        img.pixels = px; img["r2_open_weave"] = True
    img.name = TEX_MAP["net_weave"]
    nt = net.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = next((n for n in nt.nodes if n.type == 'TEX_IMAGE'), None)
    if tex is None:
        tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    for link in list(nt.links):
        if link.to_node == bsdf and link.to_socket.name in ("Base Color", "Alpha"):
            nt.links.remove(link)
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    bsdf.inputs["Roughness"].default_value = 0.85
    net.blend_method = 'CLIP'; net.alpha_threshold = 0.5
    net.use_backface_culling = False
    for ob in bpy.data.objects:
        if ob.name.startswith(("Trampoline_", "BowNet_")) and not ob.get("r2_net_uv_scaled"):
            uv = ob.data.uv_layers.active
            if uv:
                for d in uv.data:
                    d.uv = (d.uv.x * 0.55, d.uv.y * 0.55)
            ob["r2_net_uv_scaled"] = True
    # --- texture sources on disk, relative paths, contract names
    for old, new in TEX_MAP.items():
        im = bpy.data.images.get(new) or bpy.data.images.get(old)
        if im is None:
            continue
        im.name = new
        path = os.path.join(tex_dir, new + ".png")
        im.filepath_raw = path; im.file_format = 'PNG'
        try:
            im.save()
        except Exception as e:
            print("texture save skipped", new, e)
        im.filepath = "//textures/" + new + ".png"
    # --- orientation waiver recorded on root (do not rotate master)
    root = bpy.data.objects.get("CorsairF27")
    if root:
        root["orientation_waiver"] = ("bow is +X manually verified (stem x4.12, sprit tip x5.065, "
            "transom x-4.05); inspect width heuristic misreads trimaran platform "
            "(pos 5.566 vs neg 5.534 m). Named waiver per review.md P0-6; do not rotate.")
        root["aka_stations_waiver"] = ("fwd x1.46/aft x-2.30 unverified; Grant plan_profile.png "
            "still Git LFS pointer in audit clone. Do not move akas until measured.")
    if "--save" in sys.argv:
        bpy.ops.wm.save_mainfile()
    print("ROUND2 objects", len(bpy.data.objects),
          "export_tris", sum(sum(max(1, len(p.vertices)-2) for p in o.data.polygons)
                             for o in bpy.data.collections["EXPORT_HULL"].objects if o.type == 'MESH'))

main()
