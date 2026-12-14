import bpy, sys, math
src, dst = sys.argv[sys.argv.index('--')+1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
meshes=[o for o in bpy.data.objects if o.type=='MESH']
print('SRC tris', sum(len(m.data.polygons) for m in meshes))
bpy.ops.object.select_all(action='DESELECT')
for m in meshes: m.select_set(True)
bpy.context.view_layer.objects.active=meshes[0]
for m in meshes:
    m.parent=None
bpy.ops.object.transform_apply(location=True,rotation=True,scale=True) if False else None
for m in meshes:
    bpy.context.view_layer.objects.active=m
    mw=m.matrix_world.copy(); m.parent=None; m.matrix_world=mw
bpy.ops.object.select_all(action='DESELECT')
for m in meshes: m.select_set(True)
bpy.context.view_layer.objects.active=meshes[0]
bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
bpy.ops.object.join()
ob=bpy.context.view_layer.objects.active
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.remove_doubles(threshold=0.0005); bpy.ops.object.mode_set(mode='OBJECT')
# drop tiny loose parts (interior bits, small props): separate by loose, keep those with bbox diagonal > 6% of the largest
bpy.ops.mesh.separate(type='LOOSE') if False else None
def tris(o): return sum(len(p.vertices)-2 for p in o.data.polygons)
print('joined tris', tris(ob))
bb=[ob.matrix_world@__import__('mathutils').Vector(c) for c in ob.bound_box]
print('bbox', [min(v[i] for v in bb) for i in range(3)], [max(v[i] for v in bb) for i in range(3)])
def lod(name, target):
    o=ob.copy(); o.data=ob.data.copy(); o.name=name; bpy.context.collection.objects.link(o)
    bpy.context.view_layer.objects.active=o
    # triangulate first so the ratio is in tris
    tm=o.modifiers.new('t','TRIANGULATE'); bpy.ops.object.modifier_apply(modifier='t')
    n=tris(o); r=min(1.0,target/n)
    d=o.modifiers.new('d','DECIMATE'); d.decimate_type='COLLAPSE'; d.ratio=r; d.use_collapse_triangulate=True
    bpy.ops.object.modifier_apply(modifier='d')
    print(name,'tris',tris(o)); return o
bpy.ops.object.select_all(action='DESELECT')
a=lod('SpanishColonial_LOD0',4500); b=lod('SpanishColonial_LOD1',900)
bpy.data.objects.remove(ob,do_unlink=True)
for img in bpy.data.images:
    if img.size[0]>1024:
        print('tex',img.name,tuple(img.size)); img.scale(1024,1024)
bpy.ops.export_scene.gltf(filepath=dst, export_format='GLB', export_image_format='JPEG', export_jpeg_quality=85, export_apply=True, export_yup=True)
