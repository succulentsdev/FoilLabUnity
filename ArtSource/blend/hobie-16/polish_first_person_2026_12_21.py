# Hobie 16 first-person polish on the master (in place): trampoline weave set, round lacing through the grommets,
# hem / webbing / lacing materials, and relinks of three textures that pointed at a Windows temp folder.
# usage: python3 h16_polish.py <H16_master.blend>   (run from ArtSource/blend/hobie-16)
import bpy, bmesh, sys, os, math
from collections import defaultdict
from mathutils import Vector
path = os.path.abspath(sys.argv[1])
bpy.ops.wm.open_mainfile(filepath=path)

# ---- 1. relink textures that point at AppData/Local/Temp/_pbr (they exist in ArtSource/blend/_pbr)
for im in bpy.data.images:
    if im.filepath and 'AppData' in im.filepath:
        im.filepath = '//../_pbr/' + os.path.basename(im.filepath); im.reload()
        print('relinked', im.name, '->', im.filepath)

def img(rel, data=True):
    name = os.path.basename(rel)
    im = bpy.data.images.get(name)
    if im is None:
        im = bpy.data.images.load(rel, check_existing=True); im.filepath = rel
    im.colorspace_settings.name = 'Non-Color' if data else 'sRGB'
    return im

def pbr(mat, base_rgb=None, base_img=None, normal=None, orm=None, scale=1.0, nstr=1.0, uv_scale=None):
    """Rebuild a material as BoatPBR-style nodes: [base map] + normal + ORM -> Principled + glTF occlusion."""
    nt = mat.node_tree; old = nt.nodes.get('Principled BSDF')
    keep = {k: (old.inputs[k].default_value[:] if hasattr(old.inputs[k].default_value, '__len__') else old.inputs[k].default_value)
            for k in ('Base Color', 'Roughness', 'Metallic')} if old else {}
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial'); b = nt.nodes.new('ShaderNodeBsdfPrincipled'); b.name = 'Principled BSDF'
    nt.links.new(b.outputs[0], out.inputs['Surface'])
    for k, val in keep.items(): b.inputs[k].default_value = val
    if base_rgb: b.inputs['Base Color'].default_value = (*base_rgb, 1)
    tc = nt.nodes.new('ShaderNodeTexCoord'); tc.name = 'BoatPBR_TexCoord'
    mp = nt.nodes.new('ShaderNodeMapping'); mp.name = 'BoatPBR_Mapping'
    sc = uv_scale or (scale, scale, scale); mp.inputs['Scale'].default_value = sc
    nt.links.new(tc.outputs['UV'], mp.inputs['Vector'])
    if base_img:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = base_img; t.name = 'BoatPBR_BaseTex'
        nt.links.new(mp.outputs[0], t.inputs[0]); nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    if normal:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = normal; t.name = 'BoatPBR_NormalTex'
        nm = nt.nodes.new('ShaderNodeNormalMap'); nm.name = 'BoatPBR_NormalMap'; nm.inputs['Strength'].default_value = nstr
        nt.links.new(mp.outputs[0], t.inputs[0]); nt.links.new(t.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs[0], b.inputs['Normal'])
    if orm:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = orm; t.name = 'BoatPBR_OrmTex'
        sp = nt.nodes.new('ShaderNodeSeparateColor'); sp.name = 'BoatPBR_OrmSplit'
        nt.links.new(mp.outputs[0], t.inputs[0]); nt.links.new(t.outputs['Color'], sp.inputs[0])
        nt.links.new(sp.outputs['Green'], b.inputs['Roughness']); nt.links.new(sp.outputs['Blue'], b.inputs['Metallic'])
        grp = bpy.data.node_groups.get('glTF Material Output')
        if grp:
            g = nt.nodes.new('ShaderNodeGroup'); g.node_tree = grp; g.name = 'BoatPBR_GltfOut'
            nt.links.new(sp.outputs['Red'], g.inputs['Occlusion'])
    return b

M = bpy.data.materials
T = '//textures/'
# ---- 2. trampoline: PVC-coated charcoal plain weave, 4.8 mm pitch (UVs are metres; 5.2083 tiles/m)
b = pbr(M['Mat_Trampoline'], base_img=img(T + 'tex_hobie-16_tramp_mesh_basecolor.png', False),
        normal=img(T + 'tex_hobie-16_tramp_mesh_normal.png'), orm=img(T + 'tex_hobie-16_tramp_mesh_orm.png'),
        scale=5.2083, nstr=1.0)
b.inputs['Sheen Weight'].default_value = 0.2; b.inputs['Sheen Roughness'].default_value = 0.55
b.inputs['Sheen Tint'].default_value = (0.35, 0.36, 0.38, 1)
# ---- 3. lacing: black braided polyester line (rope normal around/along the tube UVs built below)
b = pbr(M['Mat_Trampoline_Lacing'], base_rgb=(0.022, 0.022, 0.024),
        normal=img('//../_pbr/standardrope_normal.png'), scale=1.0, nstr=0.8)
b.inputs['Roughness'].default_value = 0.62; b.inputs['Metallic'].default_value = 0.0
# ---- 4. hems: black vinyl edge tape; webbing hiking straps: black polyester webbing; grommets: stainless
b = pbr(M['Mat_Tramp_Hem'], base_rgb=(0.016, 0.016, 0.017),
        normal=img('//../_pbr/weavepatterntrampolinefabric_normal.png'), orm=img('//../_pbr/weavepatterntrampolinefabric_orm_r32_m10_a08_c15.png'), scale=18.0, nstr=0.35)
b = pbr(M['Mat_Webbing_Black'], base_rgb=(0.02, 0.02, 0.021),
        normal=img('//../_pbr/weavepatterntrampolinefabric_normal.png'), orm=img('//../_pbr/weavepatterntrampolinefabric_orm_r32_m10_a08_c15.png'), scale=30.0, nstr=0.9)
g = M['Mat_Grommet_Metal'].node_tree.nodes['Principled BSDF']
g.inputs['Base Color'].default_value = (0.58, 0.58, 0.56, 1); g.inputs['Roughness'].default_value = 0.3

# ---- 5. round lacing through the grommets (replaces the flat white zig-zag ribbons)
o = bpy.data.objects['Trampoline_Lacing_Straps']; me = o.data
names = [s.material.name for s in o.material_slots]
lace_idx = names.index('Mat_Trampoline_Lacing')
bm = bmesh.new(); bm.from_mesh(me)
# grommet centres = loose grommet islands
gfaces = [f for f in bm.faces if names[f.material_index] == 'Mat_Grommet_Metal']
seen = set(); centres = []
for f in gfaces:
    if f.index in seen: continue
    st = [f]; vs = set(); seen.add(f.index)
    while st:
        h = st.pop(); vs.update(h.verts)
        for e in h.edges:
            for k in e.link_faces:
                if k.index not in seen and names[k.material_index] == 'Mat_Grommet_Metal': seen.add(k.index); st.append(k)
    c = sum((v.co for v in vs), Vector()) / len(vs); centres.append(c)
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index == lace_idx], context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
seam = [c for c in centres if abs(c.y) < 0.04 and c.x > -1.22]
aft = [c for c in centres if c.x < -1.22]
print('grommets', len(centres), 'seam', len(seam), 'aft', len(aft))
def pairs(cs, key, side):
    A = sorted([c for c in cs if side(c)], key=key); B = sorted([c for c in cs if not side(c)], key=key)
    return A, B
seamA, seamB = pairs(seam, lambda c: c.x, lambda c: c.y > 0)
aftA, aftB = pairs(aft, lambda c: c.y, lambda c: c.x < -1.27)
R, SIDES = 0.0024, 5
hem_idx = names.index('Mat_Tramp_Hem')
HEM_TOP = max(v.co.z for f in bm.faces if f.material_index == hem_idx for v in f.verts)
print('hem top', HEM_TOP)
lb = bmesh.new(); uv_layer = lb.loops.layers.uv.new('UVMap')
def tube(pts):
    # parallel-transport frames, closed ring of SIDES, UV u around / v = length / circumference
    n = len(pts); rings = []; s = 0.0; prev_n = None
    for k in range(n):
        t = (pts[min(k + 1, n - 1)] - pts[max(k - 1, 0)])
        t = t.normalized() if t.length > 1e-7 else Vector((1, 0, 0))
        nn = None
        if prev_n is not None:
            pr = prev_n - t * prev_n.dot(t)
            if pr.length > 1e-4: nn = pr.normalized()
        if nn is None:
            a = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0)); nn = (a - t * a.dot(t)).normalized()
        prev_n = nn; bb = t.cross(nn)
        if k: s += (pts[k] - pts[k - 1]).length
        ring = [lb.verts.new(pts[k] + R * (math.cos(2 * math.pi * q / SIDES) * nn + math.sin(2 * math.pi * q / SIDES) * bb)) for q in range(SIDES)]
        rings.append((ring, s))
    circ = 2 * math.pi * R
    for k in range(n - 1):
        (r0, s0), (r1, s1) = rings[k], rings[k + 1]
        for q in range(SIDES):
            q1 = (q + 1) % SIDES
            f = lb.faces.new((r0[q], r0[q1], r1[q1], r1[q])); f.smooth = True
            uq0, uq1 = q / SIDES, (q + 1) / SIDES
            for lp, (uu, vv) in zip(f.loops, ((uq0, s0 / circ), (uq1, s0 / circ), (uq1, s1 / circ), (uq0, s1 / circ))):
                lp[uv_layer].uv = (uu, vv)
    # end caps
    for ring in (rings[0][0], rings[-1][0]):
        f = lb.faces.new(ring if ring is rings[-1][0] else list(reversed(ring))); f.smooth = False
def lace(A, B, axis):
    # pair each A grommet with the nearest unused B grommet along the seam (columns can differ in count)
    used = set(); zz = []
    for a in A:
        cand = [(abs(getattr(b, axis) - getattr(a, axis)), i) for i, b in enumerate(B) if i not in used]
        if not cand: break
        d, i = min(cand)
        if d > 0.035: continue
        used.add(i); zz += [a, B[i]]
    pts = []
    for k in range(len(zz) - 1):
        p, q = zz[k], zz[k + 1]
        if k == 0: pts += [p + Vector((0, 0, -0.010)), p + Vector((0, 0, -0.002))]
        for t in (0.15, 0.5, 0.85):
            c = p.lerp(q, t); c.z = max(p.z, q.z) + 0.0030 + R + 0.0025 * math.sin(math.pi * t)
            pts.append(c)
        qq = q.copy(); qq.z = q.z + 0.0030 + R * 0.4
        pts += [qq, q + Vector((0, 0, -0.010))] if k == len(zz) - 2 else [qq]
    tube(pts)
lace(seamA, seamB, 'x'); lace(aftA, aftB, 'y')
bm.to_mesh(me); bm.free(); me.update()
lm = bpy.data.meshes.new('Trampoline_Lacing'); lb.to_mesh(lm); lb.free()
lo = bpy.data.objects.new('Trampoline_Lacing', lm); lm.materials.append(M['Mat_Trampoline_Lacing'])
for c in o.users_collection: c.objects.link(lo)
lo.parent = o.parent; lo.matrix_world = o.matrix_world.copy()
# drop the now-unused lacing slot from the straps object
o.active_material_index = lace_idx
with bpy.context.temp_override(object=o, active_object=o, selected_objects=[o]):
    bpy.ops.object.material_slot_remove()
# trampoline object gets smooth shading kept; save
bpy.ops.wm.save_as_mainfile(filepath=path, compress=True)
print('saved', path)
